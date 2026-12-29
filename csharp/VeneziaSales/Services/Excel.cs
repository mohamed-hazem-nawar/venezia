using System.Collections.Generic;
using ClosedXML.Excel;
using VeneziaSales.ViewModels;

namespace VeneziaSales.Services;

public static class Excel
{
    public static void Export(string path, string sheetName, IList<Col> columns, IEnumerable<string[]> rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add(Clean(sheetName));
        ws.RightToLeft = true;   // RTL — الكود على اليمين

        for (int c = 0; c < columns.Count; c++)
        {
            var cell = ws.Cell(1, c + 1);
            cell.Value = columns[c].Header;
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#221B5E");
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }

        int r = 2;
        foreach (var row in rows)
        {
            for (int c = 0; c < columns.Count && c < row.Length; c++)
                ws.Cell(r, c + 1).Value = row[c];
            r++;
        }

        ws.SheetView.FreezeRows(1);
        ws.Columns().AdjustToContents();
        wb.SaveAs(path);
    }

    private static string Clean(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "Sheet1";
        foreach (var ch in new[] { '\\', '/', '*', '?', ':', '[', ']' }) s = s.Replace(ch, ' ');
        return s.Length > 31 ? s.Substring(0, 31) : s;
    }
}
