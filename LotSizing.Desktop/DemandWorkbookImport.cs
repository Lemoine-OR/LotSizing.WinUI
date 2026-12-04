using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace LotSizing.Desktop;

internal sealed record DemandImportedRow(
    int? Reference, string Article, string ReferenceAddress, IReadOnlyList<DemandImportedCell> Cells);

internal sealed record DemandImportedCell(string Address, string Raw, double? Value, string? Error);

internal sealed record DemandWorkbookImport(string Center, int Horizon, IReadOnlyList<DemandImportedRow> Rows)
{
    private const int HeaderRow = 4;
    private const int MaximumHorizon = 16_382;
    private const int MaximumCells = 250_000;
    private const int MaximumXmlBytes = 24 * 1024 * 1024;
    private const int MaximumWorkbookBytes = 40 * 1024 * 1024;
    private const int MaximumExcelRow = 1_048_576;
    private const int MaximumExcelColumn = 16_384;

    public static DemandWorkbookImport Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var buffered = stream.CanSeek ? null : BufferWorkbook(stream);
        var source = buffered ?? stream;
        if (source.Length > MaximumWorkbookBytes)
            throw new InvalidDataException("Le classeur dépasse la taille maximale d’import.");

        try
        {
            using var archive = OpenArchive(source);
            return ReadWorkbook(archive);
        }
        catch (XmlException error)
        {
            throw new InvalidDataException("Le classeur contient une partie XML illisible.", error);
        }
    }

    private static MemoryStream BufferWorkbook(Stream stream)
    {
        var buffered = new MemoryStream();
        try
        {
            var buffer = new byte[81_920];
            int count;
            while ((count = stream.Read(buffer)) != 0)
            {
                if (buffered.Length + count > MaximumWorkbookBytes)
                    throw new InvalidDataException("Le classeur dépasse la taille maximale d’import.");
                buffered.Write(buffer, 0, count);
            }
            buffered.Position = 0;
            return buffered;
        }
        catch
        {
            buffered.Dispose();
            throw;
        }
    }

    private static ZipArchive OpenArchive(Stream source)
    {
        try
        {
            return new ZipArchive(source, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException error)
        {
            throw new InvalidDataException("Ce fichier n’est pas un classeur Excel lisible au format .xlsx.", error);
        }
    }

    private static DemandWorkbookImport ReadWorkbook(ZipArchive archive)
    {
        var packageRelationships = ReadPart(archive, "_rels/.rels");
        var workbookPath = ResolveTarget("", GetRelationship(packageRelationships, "officeDocument"));
        var workbook = ReadPart(archive, workbookPath);
        var relationships = ReadPart(archive, RelationshipPath(workbookPath));
        var demandSheets = workbook.Elements().Where(element => element.Name.LocalName == "sheets")
            .Elements().Where(element => element.Name.LocalName == "sheet" &&
                string.Equals((string?)element.Attribute("name"), "Demandes", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (demandSheets.Length != 1)
            throw new InvalidDataException("Le classeur doit contenir une feuille « Demandes ».");

        var id = demandSheets[0].Attributes().FirstOrDefault(attribute =>
            attribute.Name.LocalName == "id" && attribute.Name.Namespace != XNamespace.None)?.Value;
        if (string.IsNullOrEmpty(id))
            throw new InvalidDataException("La feuille « Demandes » n’est pas reliée au classeur.");

        var sheetPath = ResolveTarget(workbookPath, GetRelationship(relationships, "worksheet", id));
        var sheet = ReadPart(archive, sheetPath);
        var sharedPart = relationships.Elements().FirstOrDefault(element => IsRelationship(element, "sharedStrings"));
        var sharedStrings = sharedPart is null ? Array.Empty<string>() : ReadPart(archive,
            ResolveTarget(workbookPath, sharedPart)).Elements()
            .Where(element => element.Name.LocalName == "si").Select(RichText).ToArray();

        XNamespace ns = sheet.Name.Namespace;
        var sheetData = sheet.Element(ns + "sheetData")
            ?? throw new InvalidDataException("La grille de la feuille « Demandes » est absente.");
        var rows = ReadRows(sheetData, ns);
        var center = GetText(rows.GetValueOrDefault(1)?.GetValueOrDefault(2), sharedStrings, "B1");
        var horizonText = GetText(rows.GetValueOrDefault(2)?.GetValueOrDefault(2), sharedStrings, "B2");
        if (string.IsNullOrWhiteSpace(center))
            throw new InvalidDataException("Le centre de distribution est absent en B1.");
        if (!TryInteger(horizonText, out var horizon) || horizon is < 1 or > MaximumHorizon)
            throw new InvalidDataException("L’horizon doit être un entier positif valide en B2.");

        var header = rows.GetValueOrDefault(HeaderRow)
            ?? throw new InvalidDataException("Les en-têtes sont absents à la ligne 4.");
        var (referenceColumn, articleColumn, periods) = ReadHeader(header, sharedStrings, horizon);
        var imported = new List<DemandImportedRow>();
        foreach (var (rowNumber, cells) in rows.Where(row => row.Key > HeaderRow).OrderBy(row => row.Key))
        {
            var referenceAddress = Address(referenceColumn, rowNumber);
            var articleAddress = Address(articleColumn, rowNumber);
            var referenceText = GetText(cells.GetValueOrDefault(referenceColumn), sharedStrings, referenceAddress);
            var article = GetText(cells.GetValueOrDefault(articleColumn), sharedStrings, articleAddress);
            if (string.IsNullOrWhiteSpace(referenceText) && string.IsNullOrWhiteSpace(article) &&
                !periods.Any(column => ContainsValue(cells.GetValueOrDefault(column))))
                continue;

            if ((long)(imported.Count + 1) * horizon > MaximumCells)
                throw new InvalidDataException("La grille contient trop de cellules de demande pour être importée en une fois.");

            int? reference = null;
            if (!string.IsNullOrWhiteSpace(referenceText))
            {
                if (TryInteger(referenceText, out var number) && number > 0)
                    reference = number;
            }

            var quantities = new DemandImportedCell[horizon];
            for (var period = 0; period < horizon; period++)
            {
                var column = periods[period];
                quantities[period] = ReadQuantity(cells.GetValueOrDefault(column), sharedStrings, Address(column, rowNumber));
            }
            imported.Add(new DemandImportedRow(reference, article.Trim(), referenceAddress, quantities));
        }

        return new DemandWorkbookImport(center.Trim(), horizon, imported);
    }

    private static (int Reference, int Article, int[] Periods) ReadHeader(
        Dictionary<int, XElement> header, string[] sharedStrings, int horizon)
    {
        var reference = 0;
        var article = 0;
        var periods = new int[horizon];
        foreach (var (column, cell) in header)
        {
            var address = Address(column, HeaderRow);
            var name = GetText(cell, sharedStrings, address).Trim();
            if (string.Equals(name, "Référence", StringComparison.OrdinalIgnoreCase))
            {
                if (reference != 0)
                    throw new InvalidDataException("La colonne « Référence » figure plusieurs fois à la ligne 4.");
                reference = column;
            }
            else if (string.Equals(name, "Article", StringComparison.OrdinalIgnoreCase))
            {
                if (article != 0)
                    throw new InvalidDataException("La colonne « Article » figure plusieurs fois à la ligne 4.");
                article = column;
            }
            else if (TryInteger(name.StartsWith("P", StringComparison.OrdinalIgnoreCase) ? name[1..] : name,
                out var period))
            {
                if (period < 1 || period > horizon)
                    throw new InvalidDataException($"La période en {address} dépasse l’horizon indiqué en B2.");
                if (periods[period - 1] != 0)
                    throw new InvalidDataException($"La période {period} figure plusieurs fois à la ligne 4.");
                periods[period - 1] = column;
            }
        }

        if (reference == 0 || article == 0)
            throw new InvalidDataException("Les colonnes « Référence » et « Article » sont requises à la ligne 4.");
        var missing = Array.IndexOf(periods, 0);
        if (missing != -1)
            throw new InvalidDataException($"La colonne de la période {missing + 1} est absente à la ligne 4.");
        return (reference, article, periods);
    }

    private static DemandImportedCell ReadQuantity(XElement? cell, string[] sharedStrings, string address)
    {
        if (cell is null)
            return new DemandImportedCell(address, "", null, "La quantité est vide.");

        var formula = cell.Element(cell.Name.Namespace + "f");
        if (formula is not null)
            return new DemandImportedCell(address, "=" + formula.Value, null, "Remplacez la formule par sa valeur numérique.");

        var raw = CellText(cell, sharedStrings, address);
        if (string.IsNullOrWhiteSpace(raw))
            return new DemandImportedCell(address, raw, null, "La quantité est vide.");
        var type = (string?)cell.Attribute("t");
        if (type is not (null or "n") || !double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            || !double.IsFinite(value))
            return new DemandImportedCell(address, raw, null, "La quantité doit être saisie comme un nombre Excel.");
        if (value < 0)
            return new DemandImportedCell(address, raw, null, "La quantité doit être positive ou nulle.");
        return new DemandImportedCell(address, raw, value, null);
    }

    private static bool ContainsValue(XElement? cell) => cell is not null &&
        cell.Elements().Any(element => element.Name.LocalName is "v" or "is" or "f");

    private static string GetText(XElement? cell, string[] sharedStrings, string address)
    {
        if (cell is null)
            return "";
        if (cell.Element(cell.Name.Namespace + "f") is not null)
            throw new InvalidDataException($"La cellule {address} contient une formule. Saisissez une valeur directe.");
        if ((string?)cell.Attribute("t") is "b" or "d" or "e")
            throw new InvalidDataException($"La cellule {address} contient une valeur d’identification invalide.");
        return CellText(cell, sharedStrings, address);
    }

    private static string CellText(XElement cell, string[] sharedStrings, string address)
    {
        var ns = cell.Name.Namespace;
        var value = cell.Element(ns + "v")?.Value ?? "";
        return (string?)cell.Attribute("t") switch
        {
            "inlineStr" => cell.Element(ns + "is") is XElement inline ? RichText(inline) : "",
            "s" => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var index) &&
                index >= 0 && index < sharedStrings.Length ? sharedStrings[index]
                : throw new InvalidDataException($"Le texte partagé de la cellule {address} est introuvable."),
            _ => value
        };
    }

    private static string RichText(XElement element)
    {
        var ns = element.Name.Namespace;
        return string.Concat(element.Elements().Select(child => child.Name.LocalName switch
        {
            "t" => child.Value,
            "r" => child.Element(ns + "t")?.Value,
            _ => null
        }));
    }

    private static Dictionary<int, Dictionary<int, XElement>> ReadRows(XElement data, XNamespace ns)
    {
        var rows = new Dictionary<int, Dictionary<int, XElement>>();
        var lastRow = 0;
        foreach (var row in data.Elements(ns + "row"))
        {
            var rawRow = (string?)row.Attribute("r");
            var rowNumber = lastRow + 1;
            if (rawRow is not null && !int.TryParse(rawRow, NumberStyles.None, CultureInfo.InvariantCulture, out rowNumber))
                throw new InvalidDataException("Un numéro de ligne Excel est invalide.");
            if (rowNumber is < 1 or > MaximumExcelRow)
                throw new InvalidDataException("Un numéro de ligne Excel est hors limites.");

            var cells = new Dictionary<int, XElement>();
            if (!rows.TryAdd(rowNumber, cells))
                throw new InvalidDataException($"La ligne Excel {rowNumber} figure plusieurs fois.");
            var lastColumn = 0;
            foreach (var cell in row.Elements(ns + "c"))
            {
                var address = (string?)cell.Attribute("r");
                var column = address is null ? lastColumn + 1 : ParseColumn(address, rowNumber);
                if (column is < 1 or > MaximumExcelColumn || !cells.TryAdd(column, cell))
                    throw new InvalidDataException($"Une cellule Excel est invalide ou dupliquée à la ligne {rowNumber}.");
                lastColumn = column;
            }
            lastRow = rowNumber;
        }
        return rows;
    }

    private static int ParseColumn(string address, int rowNumber)
    {
        var index = 0;
        var column = 0;
        while (index < address.Length && char.IsAsciiLetter(address[index]))
        {
            column = column * 26 + char.ToUpperInvariant(address[index]) - 'A' + 1;
            if (column > MaximumExcelColumn)
                break;
            index++;
        }
        if (index == 0 || column > MaximumExcelColumn ||
            !int.TryParse(address.AsSpan(index), NumberStyles.None, CultureInfo.InvariantCulture, out var actualRow) ||
            actualRow != rowNumber)
            throw new InvalidDataException($"L’adresse de cellule « {address} » est invalide à la ligne {rowNumber}.");
        return column;
    }

    private static string Address(int column, int row)
    {
        var name = "";
        while (column > 0)
        {
            column--;
            name = (char)('A' + column % 26) + name;
            column /= 26;
        }
        return name + row.ToString(CultureInfo.InvariantCulture);
    }

    private static bool TryInteger(string text, out int integer)
    {
        if (decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) &&
            value == decimal.Truncate(value) && value >= int.MinValue && value <= int.MaxValue)
        {
            integer = (int)value;
            return true;
        }
        integer = 0;
        return false;
    }

    private static XElement ReadPart(ZipArchive archive, string name)
    {
        var entry = archive.GetEntry(name)
            ?? throw new InvalidDataException("Le classeur Excel est incomplet ou ne respecte pas le format attendu.");
        if (entry.Length > MaximumXmlBytes)
            throw new InvalidDataException("Une partie du classeur Excel dépasse la taille maximale d’import.");
        using var input = entry.Open();
        using var reader = XmlReader.Create(input, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaximumXmlBytes
        });
        return XDocument.Load(reader, LoadOptions.PreserveWhitespace).Root
            ?? throw new InvalidDataException("Une partie du classeur Excel est vide.");
    }

    private static XElement GetRelationship(XElement relationships, string type, string? id = null) =>
        relationships.Elements().FirstOrDefault(element => IsRelationship(element, type) &&
            (id is null || (string?)element.Attribute("Id") == id))
        ?? throw new InvalidDataException("La structure du classeur Excel ne permet pas d’ouvrir la feuille « Demandes ».");

    private static bool IsRelationship(XElement element, string type) =>
        element.Name.LocalName == "Relationship" &&
        ((string?)element.Attribute("Type"))?.EndsWith("/" + type, StringComparison.Ordinal) == true;

    private static string RelationshipPath(string part)
    {
        var index = part.LastIndexOf('/');
        return part[..(index + 1)] + "_rels/" + part[(index + 1)..] + ".rels";
    }

    private static string ResolveTarget(string part, XElement relationship)
    {
        var target = Uri.UnescapeDataString((string?)relationship.Attribute("Target") ?? "");
        if (target.Length == 0 || target.IndexOfAny(['\\', ':', '?', '#']) >= 0 ||
            string.Equals((string?)relationship.Attribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Le classeur contient un lien externe ou un chemin interne invalide.");

        var pieces = target.StartsWith('/') ? [] : part.Split('/').SkipLast(1).ToList();
        foreach (var piece in target.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (piece == "..")
            {
                if (pieces.Count == 0)
                    throw new InvalidDataException("Un chemin interne du classeur Excel est invalide.");
                pieces.RemoveAt(pieces.Count - 1);
            }
            else if (piece != ".")
                pieces.Add(piece);
        }
        return string.Join("/", pieces);
    }
}


