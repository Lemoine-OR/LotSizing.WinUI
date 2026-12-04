using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Xml.Linq;

namespace LotSizing.Desktop;

internal sealed record BomWorkbookRow(int Reference, string Component, long PerUnit);

internal sealed record BomWorkbook(string Product, int Reference, int Quantity, IReadOnlyList<BomWorkbookRow> Rows)
{
    private const long MaxExactExcelInteger = 999_999_999_999_999;
    private const string PrecisionMessage = "Hors précision Excel";
    private static readonly XNamespace Sheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace Package = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace Content = "http://schemas.openxmlformats.org/package/2006/content-types";

    public void Save(string path)
    {
        var temporary = Path.Combine(Path.GetDirectoryName(path)!, $".{Guid.NewGuid():N}.tmp");
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
                Write(zip);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    private void Write(ZipArchive zip)
    {
        var data = new XElement(Sheet + "sheetData",
            Row(1, Text("A1", "Article", bold: true), Text("B1", Product), Text("C1", Reference.ToString(CultureInfo.InvariantCulture))),
            Row(2, Text("A2", "Quantité à fabriquer", bold: true), Number("B2", Quantity, style: 2),
                Text("C2", "Modifiez B2 pour recalculer.")),
            Row(4, Text("A4", "Référence", bold: true), Text("B4", "Composant", bold: true), Text("C4", "Besoin par unité", bold: true), Text("D4", "Quantité totale", bold: true)));
        for (var index = 0; index < Rows.Count; index++)
        {
            var row = Rows[index];
            var number = index + 5;
            var coefficient = row.PerUnit <= MaxExactExcelInteger
                ? Number($"C{number}", row.PerUnit)
                : Text($"C{number}", row.PerUnit.ToString(CultureInfo.InvariantCulture));
            var total = (BigInteger)row.PerUnit * Quantity;
            var formula = $"IF(IFERROR(AND(ISNUMBER($B$2),$B$2>=1,$B$2<={int.MaxValue},$B$2=INT($B$2)),FALSE)," +
                $"IF(IFERROR(AND(ISNUMBER(C{number}),C{number}*$B$2<={MaxExactExcelInteger}),FALSE),C{number}*$B$2,\"{PrecisionMessage}\"),\"Quantité invalide\")";
            data.Add(Row(number, Text($"A{number}", row.Reference.ToString(CultureInfo.InvariantCulture)),
                Text($"B{number}", row.Component), coefficient, Formula($"D{number}", formula, total)));
        }

        Put("[Content_Types].xml", new XElement(Content + "Types",
            new XElement(Content + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
            new XElement(Content + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")),
            Override("xl/workbook.xml", "sheet.main"), Override("xl/worksheets/sheet1.xml", "worksheet"), Override("xl/styles.xml", "styles")));
        Put("_rels/.rels", new XElement(Package + "Relationships", Relation("rId1", "officeDocument", "xl/workbook.xml")));
        Put("xl/workbook.xml", new XElement(Sheet + "workbook",
            new XElement(Sheet + "bookViews", new XElement(Sheet + "workbookView")),
            new XElement(Sheet + "sheets", new XElement(Sheet + "sheet", new XAttribute("name", "Nomenclature"),
                new XAttribute("sheetId", 1), new XAttribute(Office + "id", "rId1"))),
            new XElement(Sheet + "calcPr", new XAttribute("calcMode", "auto"), new XAttribute("fullCalcOnLoad", 1))));
        Put("xl/_rels/workbook.xml.rels", new XElement(Package + "Relationships",
            Relation("rId1", "worksheet", "worksheets/sheet1.xml"), Relation("rId2", "styles", "styles.xml")));
        Put("xl/worksheets/sheet1.xml", new XElement(Sheet + "worksheet",
            new XElement(Sheet + "sheetViews", new XElement(Sheet + "sheetView", new XAttribute("workbookViewId", 0),
                new XElement(Sheet + "pane", new XAttribute("ySplit", 4), new XAttribute("topLeftCell", "A5"),
                    new XAttribute("activePane", "bottomLeft"), new XAttribute("state", "frozen")))),
            new XElement(Sheet + "cols", Column(1, 25), Column(2, 44), Column(3, 31), Column(4, 28)), data,
            new XElement(Sheet + "autoFilter", new XAttribute("ref", $"A4:D{Rows.Count + 4}")),
            new XElement(Sheet + "dataValidations", new XAttribute("count", 1),
                new XElement(Sheet + "dataValidation", new XAttribute("type", "whole"), new XAttribute("operator", "between"),
                    new XAttribute("showErrorMessage", 1), new XAttribute("errorStyle", "stop"), new XAttribute("sqref", "B2"),
                    new XAttribute("errorTitle", "Quantité invalide"),
                    new XAttribute("error", "Saisissez un entier compris entre 1 et 2 147 483 647."),
                    new XElement(Sheet + "formula1", 1), new XElement(Sheet + "formula2", int.MaxValue)))));
        Put("xl/styles.xml", XElement.Parse("""
            <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
              <fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><color rgb="FFFFFFFF"/><name val="Calibri"/></font></fonts>
              <fills count="4"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FF132746"/><bgColor indexed="64"/></patternFill></fill><fill><patternFill patternType="solid"><fgColor rgb="FFDCEEFF"/><bgColor indexed="64"/></patternFill></fill></fills>
              <borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>
              <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
              <cellXfs count="3"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1"/><xf numFmtId="0" fontId="0" fillId="3" borderId="0" xfId="0" applyFill="1"/></cellXfs>
              <cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>
            </styleSheet>
            """));

        void Put(string name, XElement xml)
        {
            using var stream = zip.CreateEntry(name).Open();
            new XDocument(xml).Save(stream);
        }
    }

    private static XElement Override(string name, string kind) => new(Content + "Override", new XAttribute("PartName", "/" + name),
        new XAttribute("ContentType", $"application/vnd.openxmlformats-officedocument.spreadsheetml.{kind}+xml"));

    private static XElement Relation(string id, string type, string target) => new(Package + "Relationship",
        new XAttribute("Id", id), new XAttribute("Type", Office.NamespaceName + "/" + type), new XAttribute("Target", target));

    private static XElement Row(int number, params XElement[] cells) => new(Sheet + "row", new XAttribute("r", number), cells);

    private static XElement Column(int index, int width) => new(Sheet + "col", new XAttribute("min", index), new XAttribute("max", index),
        new XAttribute("width", width), new XAttribute("customWidth", 1));

    private static XElement Text(string cell, string value, bool bold = false) => new(Sheet + "c", new XAttribute("r", cell),
        new XAttribute("t", "inlineStr"), bold ? new XAttribute("s", 1) : null,
        new XElement(Sheet + "is", new XElement(Sheet + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), value)));

    private static XElement Number(string cell, BigInteger value, int style = 0) => new(Sheet + "c", new XAttribute("r", cell),
        style == 0 ? null : new XAttribute("s", style),
        new XElement(Sheet + "v", value.ToString(CultureInfo.InvariantCulture)));

    private static XElement Formula(string cell, string formula, BigInteger cached) => new(Sheet + "c", new XAttribute("r", cell),
        cached > MaxExactExcelInteger ? new XAttribute("t", "str") : null,
        new XElement(Sheet + "f", formula),
        new XElement(Sheet + "v", cached > MaxExactExcelInteger ? PrecisionMessage : cached.ToString(CultureInfo.InvariantCulture)));
}