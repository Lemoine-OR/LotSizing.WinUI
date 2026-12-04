using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace LotSizing.Desktop;

internal sealed record DemandWorkbookRow(int? Reference, string Article, IReadOnlyList<double?> Quantities, bool Selected, string Color);

internal sealed record DemandWorkbook(
    string Center, int Horizon, int FirstPeriod, int PeriodCount, bool Grouped, bool Labels,
    IReadOnlyList<DemandWorkbookRow> Rows)
{
    private const int HeaderRow = 4;
    private static readonly XNamespace Sheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace Package = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace Content = "http://schemas.openxmlformats.org/package/2006/content-types";
    private static readonly XNamespace Drawing = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
    private static readonly XNamespace Art = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace Chart = "http://schemas.openxmlformats.org/drawingml/2006/chart";

    public void Write(string path)
    {
        if (Horizon is < 1 or > 16_382 || Rows.Count > 1_048_576 - HeaderRow)
            throw new InvalidOperationException("La grille dépasse la capacité d’une feuille Excel.");
        if (FirstPeriod < 0 || PeriodCount <= 0 || PeriodCount > Horizon || FirstPeriod > Horizon - PeriodCount)
            throw new InvalidOperationException("La plage des périodes du graphique est invalide.");

        var series = Rows.Select((row, index) => (row, index)).Where(entry => entry.row.Selected).ToArray();
        if (series.Length > 255)
            throw new InvalidOperationException("Excel accepte jusqu’à 255 séries par graphique. Réduisez le nombre d’articles sélectionnés.");

        var destination = Path.GetFullPath(path);
        var temporary = Path.Combine(Path.GetDirectoryName(destination)!, $".{Guid.NewGuid():N}.tmp");
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
                WritePackage(zip, series);
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    private void WritePackage(ZipArchive zip, (DemandWorkbookRow Row, int Index)[] series)
    {
        var hasChart = series.Length > 0;
        WritePart("[Content_Types].xml", new XElement(Content + "Types",
            Default("rels", "application/vnd.openxmlformats-package.relationships+xml"),
            Default("xml", "application/xml"),
            Override("xl/workbook.xml", "spreadsheetml.sheet.main"),
            Override("xl/worksheets/sheet1.xml", "spreadsheetml.worksheet"),
            Override("xl/worksheets/sheet2.xml", "spreadsheetml.worksheet"),
            Override("xl/styles.xml", "spreadsheetml.styles"),
            hasChart ? Override("xl/drawings/drawing1.xml", "drawing") : null,
            hasChart ? Override("xl/charts/chart1.xml", "drawingml.chart") : null));
        WritePart("_rels/.rels", Relationships(Relation("rId1", "officeDocument", "xl/workbook.xml")));
        WritePart("xl/workbook.xml", new XElement(Sheet + "workbook",
            new XElement(Sheet + "bookViews", new XElement(Sheet + "workbookView")),
            new XElement(Sheet + "sheets", SheetNode("Demandes", 1), SheetNode("Graphique", 2))));
        WritePart("xl/_rels/workbook.xml.rels", Relationships(
            Relation("rId1", "worksheet", "worksheets/sheet1.xml"),
            Relation("rId2", "worksheet", "worksheets/sheet2.xml"),
            Relation("rId3", "styles", "styles.xml")));
        WritePart("xl/styles.xml", XElement.Parse("""
            <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
              <fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><color rgb="FFFFFFFF"/><name val="Calibri"/></font></fonts>
              <fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FF132746"/><bgColor indexed="64"/></patternFill></fill></fills>
              <borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>
              <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
              <cellXfs count="2"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1"/></cellXfs>
              <cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>
            </styleSheet>
            """));
        WritePart("xl/worksheets/sheet1.xml", DemandSheet());
        WritePart("xl/worksheets/sheet2.xml", new XElement(Sheet + "worksheet",
            new XElement(Sheet + "sheetData",
                Row(1, Text("A1", $"Demandes — {Center}", header: true)),
                Row(2, Text("A2", $"Périodes {FirstPeriod + 1} à {FirstPeriod + PeriodCount}")),
                Row(3, Text("A3", hasChart
                    ? "Les valeurs du graphique proviennent des cellules de la feuille Demandes."
                    : "Aucun article sélectionné pour le graphique."))),
            hasChart ? new XElement(Sheet + "drawing", new XAttribute(Office + "id", "rId1")) : null));
        if (hasChart)
        {
            WritePart("xl/worksheets/_rels/sheet2.xml.rels", Relationships(Relation("rId1", "drawing", "../drawings/drawing1.xml")));
            WritePart("xl/drawings/_rels/drawing1.xml.rels", Relationships(Relation("rId1", "chart", "../charts/chart1.xml")));
            WritePart("xl/drawings/drawing1.xml", ChartAnchor());
            WritePart("xl/charts/chart1.xml", BuildChart(series));
        }

        void WritePart(string name, XElement xml)
        {
            using var stream = zip.CreateEntry(name).Open();
            new XDocument(xml).Save(stream, SaveOptions.DisableFormatting);
        }
    }

    private XElement DemandSheet()
    {
        var lastColumn = ColumnName(Horizon + 2);
        var lastRow = Rows.Count + HeaderRow;
        var headers = new[] { Text($"A{HeaderRow}", "Référence", header: true), Text($"B{HeaderRow}", "Article", header: true) };
        var data = new XElement(Sheet + "sheetData",
            Row(1, Text("A1", "Centre", header: true), Text("B1", Center)),
            Row(2, Text("A2", "Horizon", header: true), Number("B2", Horizon)),
            Row(HeaderRow, headers.Concat(Enumerable.Range(0, Horizon).Select(period =>
                Text($"{ColumnName(period + 3)}{HeaderRow}", PeriodName(period), header: true))).ToArray()));
        for (var index = 0; index < Rows.Count; index++)
        {
            var row = Rows[index];
            var rowNumber = index + HeaderRow + 1;
            var cells = new List<XElement>
            {
                row.Reference is int reference ? Number($"A{rowNumber}", reference) : Text($"A{rowNumber}", ""),
                Text($"B{rowNumber}", row.Article)
            };
            for (var period = 0; period < Math.Min(Horizon, row.Quantities.Count); period++)
            {
                if (row.Quantities[period] is double quantity)
                {
                    if (!double.IsFinite(quantity) || quantity < 0)
                        throw new InvalidOperationException("Une quantité exportée doit être finie et positive ou nulle.");
                    cells.Add(Number($"{ColumnName(period + 3)}{rowNumber}", quantity));
                }
            }
            data.Add(Row(rowNumber, cells.ToArray()));
        }
        return new XElement(Sheet + "worksheet",
            new XElement(Sheet + "sheetViews", new XElement(Sheet + "sheetView", new XAttribute("workbookViewId", 0),
                new XElement(Sheet + "pane", new XAttribute("xSplit", 2), new XAttribute("ySplit", HeaderRow),
                    new XAttribute("topLeftCell", $"C{HeaderRow + 1}"), new XAttribute("activePane", "bottomRight"),
                    new XAttribute("state", "frozen")))),
            new XElement(Sheet + "cols", Column(1, 1, 14), Column(2, 2, 38), Column(3, Horizon + 2, 14)), data,
            new XElement(Sheet + "autoFilter", new XAttribute("ref", $"A{HeaderRow}:{lastColumn}{lastRow}")),
            Rows.Count == 0 ? null : new XElement(Sheet + "dataValidations", new XAttribute("count", 1),
                new XElement(Sheet + "dataValidation", new XAttribute("type", "decimal"), new XAttribute("operator", "greaterThanOrEqual"),
                    new XAttribute("allowBlank", 1), new XAttribute("showErrorMessage", 1), new XAttribute("errorStyle", "stop"),
                    new XAttribute("sqref", $"C{HeaderRow + 1}:{lastColumn}{lastRow}"),
                    new XAttribute("errorTitle", "Quantité invalide"),
                    new XAttribute("error", "Saisissez une quantité positive ou nulle."),
                    new XElement(Sheet + "formula1", 0))));
    }

    private XElement BuildChart((DemandWorkbookRow Row, int Index)[] series)
    {
        const int categoryAxis = 125321;
        const int valueAxis = 125322;
        return new XElement(Chart + "chartSpace",
            new XElement(Chart + "chart",
                C("autoTitleDeleted", 1),
                new XElement(Chart + "plotArea", new XElement(Chart + "layout"),
                    new XElement(Chart + (Grouped ? "barChart" : "lineChart"),
                        Grouped ? C("barDir", "col") : null, C("grouping", Grouped ? "clustered" : "standard"),
                        C("varyColors", 0),
                        series.Select((entry, index) => ChartSeries(entry.Row, entry.Index, index)),
                        Labels ? new XElement(Chart + "dLbls", C("dLblPos", Grouped ? "outEnd" : "t"),
                            C("showLegendKey", 0), C("showVal", 1), C("showCatName", 0), C("showSerName", 0),
                            C("showPercent", 0), C("showBubbleSize", 0)) : null,
                        Grouped ? C("gapWidth", 100) : C("marker", 1), Grouped ? null : C("smooth", 0),
                        C("axId", categoryAxis), C("axId", valueAxis)),
                    new XElement(Chart + "catAx", C("axId", categoryAxis),
                        new XElement(Chart + "scaling", C("orientation", "minMax")),
                        C("delete", 0), C("axPos", "b"), C("tickLblPos", "nextTo"),
                        C("crossAx", valueAxis), C("crosses", "autoZero"), C("auto", 1),
                        C("lblAlgn", "ctr"), C("lblOffset", 100)),
                    new XElement(Chart + "valAx", C("axId", valueAxis),
                        new XElement(Chart + "scaling", C("orientation", "minMax"), C("min", 0)),
                        C("delete", 0), C("axPos", "l"),
                        new XElement(Chart + "majorGridlines", new XElement(Chart + "spPr",
                            new XElement(Art + "ln", new XElement(Art + "solidFill",
                                new XElement(Art + "srgbClr", new XAttribute("val", "D9E2EF")))))),
                        C("tickLblPos", "nextTo"), C("crossAx", categoryAxis), C("crosses", "autoZero"),
                        C("crossBetween", "between"))),
                new XElement(Chart + "legend", C("legendPos", "b"), new XElement(Chart + "layout"), C("overlay", 0)),
                C("plotVisOnly", 1), C("dispBlanksAs", "gap")));
    }

    private XElement ChartSeries(DemandWorkbookRow row, int rowIndex, int seriesIndex)
    {
        var number = rowIndex + HeaderRow + 1;
        var firstColumn = ColumnName(FirstPeriod + 3);
        var lastColumn = ColumnName(FirstPeriod + PeriodCount + 2);
        var periods = Enumerable.Range(FirstPeriod, PeriodCount).ToArray();
        var color = row.Color.TrimStart('#');
        if (color.Length == 8)
            color = color[2..];
        var hasColor = color.Length == 6 && color.All(Uri.IsHexDigit);
        XElement Fill() => new(Art + "solidFill",
            new XElement(Art + "srgbClr", new XAttribute("val", color.ToUpperInvariant())));

        var shape = hasColor
            ? new XElement(Chart + "spPr", Grouped ? Fill() : new XElement(Art + "ln", new XAttribute("w", 28_575), Fill()))
            : null;
        var marker = Grouped ? null : new XElement(Chart + "marker", C("symbol", "circle"), C("size", 5),
            hasColor ? new XElement(Chart + "spPr", Fill(), new XElement(Art + "ln", Fill())) : null);

        // Keep chart formulas bound to the visible cells and include caches for
        // previewing the same selected window in applications that use them.
        return new XElement(Chart + "ser", C("idx", seriesIndex), C("order", seriesIndex),
            new XElement(Chart + "tx", Reference("strRef", $"'Demandes'!$B${number}",
                Cache("strCache", 1, [(0, row.Article)]))),
            shape, marker,
            new XElement(Chart + "cat", Reference("strRef", $"'Demandes'!${firstColumn}${HeaderRow}:${lastColumn}${HeaderRow}",
                Cache("strCache", PeriodCount, periods.Select((period, index) => (index, PeriodName(period)))))),
            new XElement(Chart + "val", Reference("numRef", $"'Demandes'!${firstColumn}${number}:${lastColumn}${number}",
                Cache("numCache", PeriodCount, periods.Select((period, index) =>
                    (index, period < row.Quantities.Count ? row.Quantities[period] : null))
                    .Where(point => point.Item2.HasValue)
                    .Select(point => (point.index, Format(point.Item2!.Value)))))));
    }

    private static XElement ChartAnchor()
    {
        static XElement Marker(string name, int column, int row) => new(Drawing + name,
            new XElement(Drawing + "col", column), new XElement(Drawing + "colOff", 0),
            new XElement(Drawing + "row", row), new XElement(Drawing + "rowOff", 0));

        return new XElement(Drawing + "wsDr",
            new XElement(Drawing + "twoCellAnchor", Marker("from", 0, 4), Marker("to", 15, 29),
                new XElement(Drawing + "graphicFrame", new XAttribute("macro", ""),
                    new XElement(Drawing + "nvGraphicFramePr",
                        new XElement(Drawing + "cNvPr", new XAttribute("id", 2), new XAttribute("name", "Demandes par période")),
                        new XElement(Drawing + "cNvGraphicFramePr")),
                    new XElement(Drawing + "xfrm", new XElement(Art + "off", new XAttribute("x", 0), new XAttribute("y", 0)),
                        new XElement(Art + "ext", new XAttribute("cx", 0), new XAttribute("cy", 0))),
                    new XElement(Art + "graphic", new XElement(Art + "graphicData",
                        new XAttribute("uri", Chart.NamespaceName),
                        new XElement(Chart + "chart", new XAttribute(Office + "id", "rId1"))))),
                new XElement(Drawing + "clientData")));
    }

    private static XElement Reference(string name, string formula, XElement cache) =>
        new(Chart + name, new XElement(Chart + "f", formula), cache);

    private static XElement Cache(string name, int count, IEnumerable<(int Index, string Value)> points) =>
        new(Chart + name, name == "numCache" ? new XElement(Chart + "formatCode", "General") : null,
            C("ptCount", count), points.Select(point => new XElement(Chart + "pt", new XAttribute("idx", point.Index),
                new XElement(Chart + "v", point.Value))));

    private static XElement C(string name, object value) => new(Chart + name, new XAttribute("val", value));
    private static string PeriodName(int period) => (period + 1).ToString(CultureInfo.InvariantCulture);
    private static string Format(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    private static string ColumnName(int column)
    {
        var name = "";
        while (column > 0)
        {
            column--;
            name = (char)('A' + column % 26) + name;
            column /= 26;
        }
        return name;
    }

    private static XElement Default(string extension, string type) => new(Content + "Default",
        new XAttribute("Extension", extension), new XAttribute("ContentType", type));

    private static XElement Override(string name, string kind) => new(Content + "Override",
        new XAttribute("PartName", "/" + name),
        new XAttribute("ContentType", $"application/vnd.openxmlformats-officedocument.{kind}+xml"));

    private static XElement Relationships(params XElement[] relationships) => new(Package + "Relationships", relationships);

    private static XElement Relation(string id, string type, string target) => new(Package + "Relationship",
        new XAttribute("Id", id), new XAttribute("Type", Office.NamespaceName + "/" + type), new XAttribute("Target", target));

    private static XElement SheetNode(string name, int id) => new(Sheet + "sheet", new XAttribute("name", name),
        new XAttribute("sheetId", id), new XAttribute(Office + "id", $"rId{id}"));

    private static XElement Row(int number, params XElement[] cells) => new(Sheet + "row", new XAttribute("r", number), cells);

    private static XElement Column(int first, int last, int width) => new(Sheet + "col", new XAttribute("min", first),
        new XAttribute("max", last), new XAttribute("width", width), new XAttribute("customWidth", 1));

    private static XElement Text(string cell, string value, bool header = false) => new(Sheet + "c", new XAttribute("r", cell),
        new XAttribute("t", "inlineStr"), header ? new XAttribute("s", 1) : null,
        new XElement(Sheet + "is", new XElement(Sheet + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), value)));

    private static XElement Number(string cell, double number) => new(Sheet + "c", new XAttribute("r", cell),
        new XElement(Sheet + "v", Format(number)));
}


