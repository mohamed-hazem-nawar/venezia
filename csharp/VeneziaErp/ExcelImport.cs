using VeneziaErp.Data;
using System.Data.Common;
using ClosedXML.Excel;

namespace VeneziaErp;

/// <summary>
/// نموذج فاتورة Excel واستيرادها — نقل invoice_form.save_template/parse + invoice_import.import_invoices (محلي):
/// الموظف بينزّل نموذج فاضي، بيملاه، ويرجّعه استيراد → فواتير نهائية بتخصم من المخزن. الرقم المكرّر بيترفض.
/// </summary>
public static class ExcelImport
{
    // أعمدة الهيدر (label ← key) — محلي
    static readonly (string Label, string Key)[] Head =
    {
        ("رقم الفاتورة", "number"), ("التاريخ", "date"), ("كود العميل", "code"), ("اسم العميل", "name"),
        ("الرقم الضريبي", "tax"), ("طريقة الدفع", "payment"), ("رقم إذن التسليم", "de"), ("ملاحظات", "notes"),
    };
    static readonly string[] LineHead = { "م", "كود الصنف", "اسم الصنف", "المقاس", "الفرز", "الكراتين", "الكمية م2", "سعر المتر", "خصم %", "الإجمالي قبل الضريبة" };
    const int Lines = 25;

    // مفاتيح القراءة (key → بدائل العناوين) — زي KEYS/LKEYS
    static readonly Dictionary<string, string[]> Keys = new()
    {
        ["number"] = new[] { "رقم الفاتورة" }, ["date"] = new[] { "التاريخ", "تاريخ الفاتورة" },
        ["code"] = new[] { "كود العميل", "كود الوكيل", "الكود" }, ["name"] = new[] { "اسم العميل", "اسم الوكيل", "العميل" },
        ["de"] = new[] { "رقم إذن التسليم", "إذن التسليم" }, ["notes"] = new[] { "ملاحظات" },
        ["tax"] = new[] { "الرقم الضريبي" }, ["payment"] = new[] { "طريقة الدفع", "الدفع" },
    };
    static readonly Dictionary<string, string[]> LKeys = new()
    {
        ["code"] = new[] { "كود الصنف", "الكود" }, ["boxes"] = new[] { "الكراتين", "كمية ك" },
        ["qty"] = new[] { "الكمية م2", "كمية م", "الامتار" }, ["price"] = new[] { "سعر المتر", "السعر" }, ["disc"] = new[] { "خصم %", "الخصم" },
    };

    static string Norm(string s) => (s ?? "").Trim().Replace("ى", "ي").Replace("أ", "ا").Replace("إ", "ا").Replace("ة", "ه");

    // ---------------------------------------------------------------- توليد النموذج
    /// <summary>نموذج فاتورة Excel فاضي (3 شيتات + تعليمات) — زي save_template محلي.</summary>
    public static void SaveTemplate(string path)
    {
        using var wb = new XLWorkbook();
        string NAVY = "0B1B2B", TEAL = "0F766E";
        for (int n = 1; n <= 3; n++)
        {
            var ws = wb.Worksheets.Add($"فاتورة {n}");
            ws.RightToLeft = true; ws.ShowGridLines = false;
            double[] widths = { 5, 18, 30, 12, 10, 11, 12, 13, 11, 16 };
            for (int i = 0; i < LineHead.Length; i++) ws.Column(i + 1).Width = widths[i];
            ws.Range(1, 1, 1, LineHead.Length).Merge();
            var t1 = ws.Cell(1, 1); t1.Value = "سيراميكا فينيسيا — Ceramica Venezia";
            t1.Style.Font.Bold = true; t1.Style.Font.FontSize = 18; t1.Style.Font.FontColor = XLColor.FromHtml("#" + NAVY); t1.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Range(2, 1, 2, LineHead.Length).Merge();
            var t2 = ws.Cell(2, 1); t2.Value = "فاتورة مبيعات (ضريبة 14%)";
            t2.Style.Font.Bold = true; t2.Style.Font.FontSize = 13; t2.Style.Font.FontColor = XLColor.FromHtml("#" + TEAL); t2.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            int r = 4;
            foreach (var (label, key) in Head)
            {
                var lc = ws.Cell(r, 2); lc.Value = label; lc.Style.Font.Bold = true; lc.Style.Font.FontColor = XLColor.White; lc.Style.Fill.BackgroundColor = XLColor.FromHtml("#" + TEAL);
                ws.Range(r, 3, r, 5).Merge();
                var vc = ws.Cell(r, 3); vc.Style.Fill.BackgroundColor = XLColor.FromHtml("#FFFBEB");
                ws.Range(r, 3, r, 5).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                if (key == "date") vc.Style.DateFormat.Format = "yyyy-mm-dd";
                r++;
            }
            int hr = r + 1;
            for (int i = 0; i < LineHead.Length; i++)
            {
                var hc = ws.Cell(hr, i + 1); hc.Value = LineHead[i]; hc.Style.Font.Bold = true; hc.Style.Font.FontColor = XLColor.White;
                hc.Style.Fill.BackgroundColor = XLColor.FromHtml("#" + NAVY); hc.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                hc.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            }
            int colQty = Array.IndexOf(LineHead, "الكمية م2") + 1, colPrice = Array.IndexOf(LineHead, "سعر المتر") + 1,
                colDisc = Array.IndexOf(LineHead, "خصم %") + 1, colTot = LineHead.Length;
            for (int k = 1; k <= Lines; k++)
            {
                int rr = hr + k; ws.Cell(rr, 1).Value = k; ws.Cell(rr, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                for (int i = 1; i <= LineHead.Length; i++) ws.Cell(rr, i).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                string cq = XLHelper.GetColumnLetterFromNumber(colQty), cp = XLHelper.GetColumnLetterFromNumber(colPrice), cd = XLHelper.GetColumnLetterFromNumber(colDisc);
                ws.Cell(rr, colTot).FormulaA1 = $"=IF({cq}{rr}=\"\",\"\",{cq}{rr}*{cp}{rr}*(1-N({cd}{rr})/100))";
                ws.Cell(rr, colTot).Style.NumberFormat.Format = "#,##0.00";
            }
            int last = hr + Lines, tr = last + 2;
            string colBefore = XLHelper.GetColumnLetterFromNumber(colTot);
            void Tot(string label, string formula, bool bold = false)
            {
                ws.Range(tr, LineHead.Length - 2, tr, LineHead.Length - 1).Merge();
                var a = ws.Cell(tr, LineHead.Length - 2); a.Value = label; a.Style.Font.Bold = true; a.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                var b = ws.Cell(tr, LineHead.Length); b.FormulaA1 = formula; b.Style.NumberFormat.Format = "#,##0.00"; b.Style.Font.Bold = bold; b.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                tr++;
            }
            Tot("الإجمالي قبل الضريبة", $"=SUM({colBefore}{hr + 1}:{colBefore}{last})");
            Tot("القيمة المضافة 14%", $"={colBefore}{tr - 1}*0.14");
            Tot("الإجمالي النهائي", $"={colBefore}{tr - 2}+{colBefore}{tr - 1}", true);
            ws.SheetView.FreezeRows(hr);
        }
        var ins = wb.Worksheets.Add("تعليمات"); ins.RightToLeft = true; ins.Column(1).Width = 110;
        string[] lines =
        {
            "نموذج فاتورة Excel — مبيعات محلي", "",
            "• كل شيت = فاتورة واحدة. عندك 3 شيتات فاضية — ولو محتاج أكتر انسخ الشيت.",
            "• اكتب في الخانات الصفرا فوق: رقم الفاتورة، التاريخ، كود العميل (أو اسمه)، طريقة الدفع.",
            "• في الجدول: كود الصنف + الكراتين (والأمتار بتتحسب لوحدها لو سبتها فاضية) + سعر المتر (لو فاضي بياخد سعر الصنف).",
            "• اسم الصنف والمقاس والفرز مش لازم — البرنامج بياخدهم من دليل الأصناف بالكود.",
            "• الضريبة 14% بتتحسب لوحدها.",
            "• رقم فاتورة موجود قبل كده في البرنامج مش هيتكرر (البرنامج بيرفضه).",
            "• الفواتير المستوردة بتبقى نهائية وبتخصم من المخزن.",
        };
        for (int i = 0; i < lines.Length; i++) { var cc = ins.Cell(i + 1, 1); cc.Value = lines[i]; if (i == 0) { cc.Style.Font.Bold = true; cc.Style.Font.FontSize = 14; cc.Style.Font.FontColor = XLColor.FromHtml("#" + TEAL); } }
        wb.SaveAs(path);
    }

    /// <summary>نموذج استيراد دليل الأصناف — نقل ItemsPage.template (العناوين + مثال + تعليمات).</summary>
    public static void SaveItemsTemplate(string path)
    {
        string[] head = { "كود الصنف", "اسم الصنف", "باركود GS1", "المقاس", "الفئة العامة", "النوع", "الفرز",
            "مواصفات التسعير", "اللون", "البلاطات", "المتر", "السعر", "السعر بالدولار", "حد الطلب (م2)", "الحالة" };
        object[] ex = { "1010101", "بورسلين ماربل وايت 60×60", "6221234567890", "60×60", "بورسلين", "أرضيات", "أول",
            "عادي", "أبيض", 4, 1.44, 285, 6.5, 500, "نشط" };
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("دليل الأصناف"); ws.RightToLeft = true;
        for (int i = 0; i < head.Length; i++)
        {
            var hc = ws.Cell(1, i + 1); hc.Value = head[i]; hc.Style.Font.Bold = true; hc.Style.Font.FontColor = XLColor.White;
            hc.Style.Fill.BackgroundColor = XLColor.FromHtml("#0B1B2B"); hc.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Column(i + 1).Width = 16;
        }
        for (int i = 0; i < ex.Length; i++)
        {
            var cell = ws.Cell(2, i + 1);
            if (ex[i] is int iv) cell.Value = iv; else if (ex[i] is double dv) cell.Value = dv; else cell.Value = ex[i].ToString();
        }
        var ins = wb.Worksheets.Add("تعليمات"); ins.RightToLeft = true; ins.Column(1).Width = 110;
        string[] notes =
        {
            "نموذج استيراد دليل الأصناف", "",
            "• كود الصنف إجباري — لو الكود موجود الصنف بيتحدّث، ولو جديد بيتضاف.",
            "• الصنف الجديد لازم يبقى ليه اسم.",
            "• السعر بالجنيه للمتر، و«السعر بالدولار» ده سعر التصدير للمتر.",
            "• لو سبت خانة السعر فاضية، السعر القديم بيفضل زي ما هو (مش بيتمسح).",
            "• المتر = السعة المترية للكرتونة (م²).",
            "• «حد الطلب (م²)»: لو رصيد الصنف قل عنه بيظهر تنبيه (فاضي = من غير تنبيه).",
            "• الحالة: نشط أو معطل. الفرز: أول / ثاني / تجاري / رابع.",
        };
        for (int i = 0; i < notes.Length; i++) { var cc = ins.Cell(i + 1, 1); cc.Value = notes[i]; if (i == 0) { cc.Style.Font.Bold = true; cc.Style.Font.FontSize = 14; cc.Style.Font.FontColor = XLColor.FromHtml("#0F766E"); } }
        wb.SaveAs(path);
    }

    // ---------------------------------------------------------------- تصدير دليل الأصناف (export_view)

    static readonly string[] ItemHead =
        { "الكود", "الاسم", "المقاس", "النوع", "الفرز", "اللون", "م²/كرتونة", "سعر المتر", "مواصفات التسعير", "GS1", "الحالة", "الرصيد (كرتونة)" };

    /// <summary>تصدير الأصناف الظاهرة (rows = نفس أعمدة ItemRowsFiltered) لملف xlsx — RTL، هيدر كحلي.</summary>
    public static void ExportItems(string path, List<string[]> rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("دليل الأصناف"); ws.RightToLeft = true;
        for (int i = 0; i < ItemHead.Length; i++)
        {
            var hc = ws.Cell(1, i + 1); hc.Value = ItemHead[i]; hc.Style.Font.Bold = true; hc.Style.Font.FontColor = XLColor.White;
            hc.Style.Fill.BackgroundColor = XLColor.FromHtml("#0B1B2B"); hc.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Column(i + 1).Width = i == 1 ? 32 : 13;
        }
        for (int r = 0; r < rows.Count; r++)
            for (int cI = 0; cI < ItemHead.Length && cI < rows[r].Length; cI++)
                ws.Cell(r + 2, cI + 1).Value = rows[r][cI];
        ws.SheetView.FreezeRows(1);
        wb.SaveAs(path);
    }

    // ---------------------------------------------------------------- استيراد دليل الأصناف (import_items)

    public sealed class ItemsImportResult { public int Added, Updated; public List<string> Errors = new(); }

    /// <summary>
    /// استيراد الأصناف من نموذج دليل الأصناف: upsert بالكود (موجود=تحديث، جديد=إضافة).
    /// السعر/سعر الدولار الفاضي بيحافظ على القديم (زي بايثون). بيعيد استخدام SaveItem.
    /// </summary>
    public static ItemsImportResult ImportItems(string path)
    {
        var res = new ItemsImportResult();
        IXLWorksheet ws;
        try { ws = new XLWorkbook(path).Worksheets.First(); }
        catch (Exception e) { res.Errors.Add("مش قادر أقرا الملف: " + e.Message); return res; }

        var col = new Dictionary<string, int>();
        int lastCol = ws.LastColumnUsed()?.ColumnNumber() ?? 0;
        for (int i = 1; i <= lastCol; i++) { string h = Norm(ws.Cell(1, i).GetString()); if (h.Length > 0 && !col.ContainsKey(h)) col[h] = i; }
        int C(string label) => col.TryGetValue(Norm(label), out var v) ? v : -1;
        int cCode = C("كود الصنف"), cName = C("اسم الصنف"), cGs1 = C("باركود GS1"), cSize = C("المقاس"),
            cCat = C("الفئة العامة"), cKind = C("النوع"), cSort = C("الفرز"), cSpec = C("مواصفات التسعير"),
            cColor = C("اللون"), cTiles = C("البلاطات"), cM = C("المتر"), cPrice = C("السعر"),
            cUsd = C("السعر بالدولار"), cMin = C("حد الطلب (م2)"), cActive = C("الحالة");
        if (cCode < 0) { res.Errors.Add("مفيش عمود «كود الصنف» في الملف"); return res; }

        int lastRow = ws.LastRowUsed()?.RowNumber() ?? 1;
        for (int r = 2; r <= lastRow; r++)
        {
            string G(int cc) => cc > 0 ? ws.Cell(r, cc).GetString().Trim() : "";
            double? Dn(int cc) { if (cc <= 0) return null; var s = ws.Cell(r, cc).GetString().Trim(); if (s.Length == 0) return null; return double.TryParse(s, out var v) ? v : null; }
            string code = G(cCode);
            if (code.Length == 0) continue;

            long exId = Data.Db.ItemByCode(code)?.Id ?? 0;
            var it = (exId > 0 ? Data.Db.ItemFullById(exId) : null) ?? new Data.Db.ItemFull();
            it.Id = exId; it.Code = code;
            string name = G(cName);
            if (exId == 0 && name.Length == 0) { res.Errors.Add($"سطر {r} ({code}): الصنف الجديد لازم اسم"); continue; }
            if (name.Length > 0) it.Name = name;
            void Txt(int cc, Action<string> set) { var s = G(cc); if (s.Length > 0) set(s); }
            Txt(cGs1, s => it.Gs1 = s); Txt(cSize, s => it.Size = s); Txt(cCat, s => it.Category = s);
            Txt(cKind, s => it.Kind = s); Txt(cSort, s => it.Sorting = s); Txt(cSpec, s => it.PricingSpec = s); Txt(cColor, s => it.Color = s);
            var tiles = Dn(cTiles); if (tiles.HasValue) it.TilesPerBox = tiles.Value;
            var m = Dn(cM); if (m.HasValue) it.MetersPerBox = m.Value;
            var price = Dn(cPrice); if (price.HasValue) it.Price = price.Value;        // فاضي = السعر القديم يفضل
            var usd = Dn(cUsd); if (usd.HasValue) it.PriceUsd = usd.Value;
            var min = Dn(cMin); if (min.HasValue) it.MinStock = min.Value;
            string act = G(cActive); if (act.Length > 0) it.Active = !(act.Contains("معطل") || act.Contains("موقوف") || act.Contains("غير"));

            string? err = Data.Db.SaveItem(it);
            if (err != null) res.Errors.Add($"سطر {r} ({code}): {err}");
            else if (exId > 0) res.Updated++; else res.Added++;
        }
        return res;
    }

    // ---------------------------------------------------------------- قراءة النموذج
    public sealed class ImpLine { public string Code = ""; public double Boxes, Qty, Price, Disc; public int Row; }
    public sealed class ImpInv { public string Number = "", Date = "", Code = "", Name = "", Tax = "", Payment = "", De = "", Notes = "", Sheet = ""; public List<ImpLine> Lines = new(); }

    static string CellStr(IXLWorksheet ws, int r, int col) => ws.Cell(r, col).GetString().Trim();

    // صف العناوين = أول صف فيه «كود الصنف» و(«الكراتين» أو «الكمية م2»)
    static int FormHeaderRow(IXLWorksheet ws, int maxRow)
    {
        for (int r = 1; r <= Math.Min(maxRow, 60); r++)
        {
            var set = new HashSet<string>();
            for (int cexist = 1; cexist <= 15; cexist++) { var v = CellStr(ws, r, cexist); if (v.Length > 0) set.Add(Norm(v)); }
            if (set.Contains(Norm("كود الصنف")) && (set.Contains(Norm("الكراتين")) || set.Contains(Norm("الكمية م2")))) return r;
        }
        return -1;
    }

    // القيمة بعد عنوان في منطقة الهيدر (أول خانة مش فاضية بعد العنوان)
    static string FindVal(IXLWorksheet ws, int upToRow, string[] labels)
    {
        var want = labels.Select(Norm).ToHashSet();
        for (int r = 1; r < upToRow; r++)
            for (int cexist = 1; cexist <= 12; cexist++)
            {
                var v = CellStr(ws, r, cexist);
                if (v.Length > 0 && want.Contains(Norm(v)))
                    for (int cj = cexist + 1; cj <= Math.Min(cexist + 6, 14); cj++)
                    {
                        var x = CellStr(ws, r, cj);
                        if (x.Length > 0) return x;
                    }
            }
        return "";
    }

    public static List<ImpInv> Parse(string path)
    {
        var outp = new List<ImpInv>();
        using var wb = new XLWorkbook(path);
        foreach (var ws in wb.Worksheets)
        {
            if (Norm(ws.Name) is "تعليمات" or "مثال" or "قوائم") continue;
            int maxRow = ws.LastRowUsed()?.RowNumber() ?? 0;
            if (maxRow == 0) continue;
            int hi = FormHeaderRow(ws, maxRow);
            if (hi < 0) continue;
            // خريطة أعمدة الجدول
            var hdr = new Dictionary<int, string>();
            for (int cexist = 1; cexist <= 15; cexist++) { var v = CellStr(ws, hi, cexist); if (v.Length > 0) hdr[cexist] = Norm(v); }
            int Col(string key) { foreach (var a in LKeys[key]) { var na = Norm(a); foreach (var kv in hdr) if (kv.Value == na) return kv.Key; } return -1; }
            int cCode = Col("code"), cBox = Col("boxes"), cQty = Col("qty"), cPrice = Col("price"), cDisc = Col("disc");

            string num = FindVal(ws, hi, Keys["number"]);
            if (num.Length == 0) continue;
            var inv = new ImpInv { Number = num, Sheet = ws.Name };
            inv.Date = FindVal(ws, hi, Keys["date"]); inv.Code = FindVal(ws, hi, Keys["code"]); inv.Name = FindVal(ws, hi, Keys["name"]);
            inv.Tax = FindVal(ws, hi, Keys["tax"]); inv.Payment = FindVal(ws, hi, Keys["payment"]); inv.De = FindVal(ws, hi, Keys["de"]); inv.Notes = FindVal(ws, hi, Keys["notes"]);
            for (int r = hi + 1; r <= maxRow; r++)
            {
                // لو الصف فيه «إجمالي» نوقف
                bool totals = false;
                for (int cexist = 1; cexist <= 15; cexist++) { var v = CellStr(ws, r, cexist); if (v.Contains("إجمالي") || v.Contains("الاجمالي")) { totals = true; break; } }
                if (totals) break;
                string code = cCode > 0 ? CellStr(ws, r, cCode) : "";
                if (code.Length == 0) continue;
                inv.Lines.Add(new ImpLine
                {
                    Code = code,
                    Boxes = cBox > 0 ? ws.Cell(r, cBox).GetValue<double>() : 0,
                    Qty = cQty > 0 ? SafeNum(ws, r, cQty) : 0,
                    Price = cPrice > 0 ? SafeNum(ws, r, cPrice) : 0,
                    Disc = cDisc > 0 ? SafeNum(ws, r, cDisc) : 0,
                    Row = r,
                });
            }
            if (inv.Lines.Count > 0) outp.Add(inv);
        }
        return outp;
    }

    static double SafeNum(IXLWorksheet ws, int r, int c) { try { return ws.Cell(r, c).GetValue<double>(); } catch { return 0; } }

    // ---------------------------------------------------------------- الاستيراد
    public sealed class ImportResult { public int New; public List<string> Errors = new(); public List<string[]> Preview = new(); }

    /// <summary>
    /// استيراد فواتير محلي (import_invoices kind=local): مطابقة العميل (كود قديم/اسم/ضريبي) والصنف (كود/GS1)،
    /// تحقق، حساب calc_line/calc_totals، إنشاء فاتورة نهائية + خصم مخزون. الرقم المكرّر بيترفض. apply=false معاينة.
    /// </summary>
    public static ImportResult Import(string path, bool apply)
    {
        var res = new ImportResult();
        List<ImpInv> invs;
        try { invs = Parse(path); } catch (Exception e) { res.Errors.Add("مش قادر أقرا الملف: " + e.Message); return res; }
        if (invs.Count == 0) { res.Errors.Add("مالقيتش فواتير في الملف — استخدم «نموذج فاتورة Excel»"); return res; }

        using var c = Data.Db.Open();
        // فهارس العملاء
        var byCode = new Dictionary<string, (long Id, string Name)>();
        var byName = new Dictionary<string, (long Id, string Name)>();
        var byTax = new Dictionary<string, (long Id, string Name)>();
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT id,name,COALESCE(old_code,''),COALESCE(tax_id,'') FROM customers WHERE kind!='export'";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                long id = r.Lng(0); string nm = r.Str(1), oc = r.Str(2), tx = r.Str(3);
                if (oc.Length > 0) byCode[oc.Trim()] = (id, nm);
                byName[nm.Trim()] = (id, nm);
                if (tx.Length > 0) byTax[tx.Trim()] = (id, nm);
            }
        }

        var seen = new HashSet<string>();
        using var txn = apply ? c.BeginTransaction() : null;
        foreach (var inv in invs)
        {
            string where = $"الفاتورة {inv.Number} ({inv.Sheet})";
            if (inv.Number.Length == 0) { res.Errors.Add($"{where}: رقم الفاتورة فاضي"); continue; }
            if (!seen.Add(inv.Number)) { res.Errors.Add($"{where}: الرقم متكرر في الملف"); continue; }
            if (NumberExists(c, inv.Number)) { res.Errors.Add($"{where}: الرقم موجود في البرنامج — مش هيتكرر"); continue; }

            (long Id, string Name)? cust = null;
            if (inv.Code.Length > 0 && byCode.TryGetValue(inv.Code.Trim(), out var c1)) cust = c1;
            else if (inv.Name.Length > 0 && byName.TryGetValue(inv.Name.Trim(), out var c2)) cust = c2;
            else if (inv.Tax.Length > 0 && byTax.TryGetValue(inv.Tax.Trim(), out var c3)) cust = c3;
            if (cust == null) { res.Errors.Add($"{where}: العميل «{(inv.Code.Length > 0 ? inv.Code : inv.Name)}» مش موجود"); continue; }

            var calcLines = new List<(Data.Db.ItemInfo It, double Boxes, double Qty, double Price, double Disc)>();
            bool bad = false;
            foreach (var l in inv.Lines)
            {
                var it = ItemByCodeOrGs1(c, l.Code);
                if (it == null) { res.Errors.Add($"{where} سطر {l.Row}: الصنف {l.Code} مش موجود"); bad = true; continue; }
                double qty = l.Qty > 0 ? l.Qty : Logic.Services.R3Round(l.Boxes * it.MetersPerBox);
                if (qty <= 0) { res.Errors.Add($"{where} سطر {l.Row}: الكمية صفر"); bad = true; continue; }
                double price = l.Price > 0 ? l.Price : it.Price;
                if (price <= 0) { res.Errors.Add($"{where} سطر {l.Row}: مفيش سعر للصنف {it.Code}"); bad = true; continue; }
                calcLines.Add((it, l.Boxes, qty, price, l.Disc));
            }
            if (bad || calcLines.Count == 0) { if (calcLines.Count == 0 && !bad) res.Errors.Add($"{where}: مفيش أصناف"); continue; }

            var calc = calcLines.Select(l => Logic.Services.CalcLine(l.Qty, l.Price, l.Disc, 14)).ToList();
            var t = Logic.Services.CalcTotals(calc);
            res.Preview.Add(new[] { "جديد", inv.Number, cust.Value.Name, $"{calcLines.Count} صنف", $"{t.Total:N2} ج.م" });
            res.New++;
            if (!apply) continue;

            string pay = inv.Payment.Contains("نقد") ? "نقدي" : "آجل";
            string channel = inv.Payment.Contains("نقد") ? "cash" : "local";
            string notes = (inv.De.Length > 0 ? "إذن تسليم " + inv.De + " / " : "") + "مستوردة من Excel" + (inv.Notes.Length > 0 ? " — " + inv.Notes : "");
            string date = ParseDate(inv.Date);
            long invId = CreateImportedInvoice(c, inv.Number, date, cust.Value.Id, pay, channel, notes, t);
            int k = 0;
            foreach (var (it, boxes, qty, price, disc) in calcLines)
            {
                k++; var cc = calc[k - 1];
                InsertInvoiceLine(c, invId, k, it, boxes, qty, price, disc, cc);
                // خصم المخزون (_post_stock: مبيعات)
                InsertStockMove(c, date, it.Id, qty, boxes, "مبيعات", inv.Number, invId);
            }
        }
        txn?.Commit();
        return res;
    }

    static bool NumberExists(DbConnection c, string number)
    {
        using var cmd = c.CreateCommand(); cmd.CommandText = "SELECT 1 FROM invoices WHERE number=@n LIMIT 1";
        var p = cmd.CreateParameter(); p.ParameterName = "@n"; p.Value = number; cmd.Parameters.Add(p);
        return cmd.ExecuteScalar() != null;
    }

    static Data.Db.ItemInfo? ItemByCodeOrGs1(DbConnection c, string text)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id,code,name,size,sorting,color,meters_per_box,price FROM items WHERE UPPER(code)=UPPER(@t) OR gs1=@t LIMIT 1";
        var p = cmd.CreateParameter(); p.ParameterName = "@t"; p.Value = text; cmd.Parameters.Add(p);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return null;
        return new Data.Db.ItemInfo(r.Lng(0), r.Str(1), r.IsDBNull(2) ? "" : r.Str(2), r.IsDBNull(3) ? "" : r.Str(3),
            r.IsDBNull(4) ? "" : r.Str(4), r.IsDBNull(5) ? "" : r.Str(5), r.IsDBNull(6) ? 0 : r.Dbl(6), r.IsDBNull(7) ? 0 : r.Dbl(7));
    }

    static string ParseDate(string s)
    {
        if (DateTime.TryParse(s, out var d)) return d.ToString("yyyy-MM-dd");
        return DateTime.Today.ToString("yyyy-MM-dd");
    }

    static long CreateImportedInvoice(DbConnection c, string number, string date, long custId,
        string pay, string channel, string notes, Logic.Services.Totals t)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"INSERT INTO invoices(number,date,customer_id,warehouse_id,payment,status,notes,channel,currency,rate,
            subtotal,discount,vat,total,created_by,created_at,kind)
            VALUES(@num,@date,@cust,1,@pay,'نهائية',@notes,@ch,'EGP',1,@sub,@disc,@vat,@tot,'استيراد Excel',@ca,'sale');" + Data.Db.LastIdSql();
        void A(string k, object v) { var p = cmd.CreateParameter(); p.ParameterName = k; p.Value = v; cmd.Parameters.Add(p); }
        A("@num", number); A("@date", date); A("@cust", custId); A("@pay", pay); A("@notes", notes); A("@ch", channel);
        A("@sub", t.Subtotal); A("@disc", t.Discount); A("@vat", t.Vat); A("@tot", t.Total); A("@ca", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        return (long)(cmd.ExecuteScalar() ?? 0L);
    }

    static void InsertInvoiceLine(DbConnection c, long invId, int no, Data.Db.ItemInfo it,
        double boxes, double qty, double price, double disc, Logic.Services.LineCalc cc)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"INSERT INTO invoice_lines(invoice_id,line_no,item_id,code,gs1,description,size,sorting,color,boxes,qty,unit_price,discount_pct,net,vat_rate,vat,total)
            VALUES(@inv,@no,@item,@code,@gs1,@desc,@size,@sort,@color,@bx,@qty,@price,@disc,@net,14,@vat,@tot)";
        void A(string k, object v) { var p = cmd.CreateParameter(); p.ParameterName = k; p.Value = v; cmd.Parameters.Add(p); }
        A("@inv", invId); A("@no", no); A("@item", it.Id); A("@code", it.Code); A("@gs1", "");
        A("@desc", it.Name); A("@size", it.Size); A("@sort", it.Sorting); A("@color", it.Color);
        A("@bx", boxes); A("@qty", qty); A("@price", price); A("@disc", disc); A("@net", cc.Net); A("@vat", cc.Vat); A("@tot", cc.Total);
        // gs1 من الصنف
        using var up = c.CreateCommand();
        up.CommandText = "UPDATE invoice_lines SET gs1=COALESCE((SELECT gs1 FROM items WHERE id=@item),'') WHERE invoice_id=@inv AND line_no=@no";
        void A2(string k, object v) { var p = up.CreateParameter(); p.ParameterName = k; p.Value = v; up.Parameters.Add(p); }
        A2("@item", it.Id); A2("@inv", invId); A2("@no", no);
        cmd.ExecuteNonQuery(); up.ExecuteNonQuery();
    }

    static void InsertStockMove(DbConnection c, string date, long itemId, double qty, double boxes, string kind, string number, long invId)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"INSERT INTO stock_moves(date,item_id,warehouse_id,qty,boxes,kind,invoice_id,notes,created_at)
            VALUES(@date,@item,1,@qty,@bx,@kind,@inv,@notes,@ca)";
        void A(string k, object v) { var p = cmd.CreateParameter(); p.ParameterName = k; p.Value = v; cmd.Parameters.Add(p); }
        A("@date", date); A("@item", itemId); A("@qty", -qty); A("@bx", -boxes); A("@kind", kind); A("@inv", invId);
        A("@notes", number); A("@ca", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        cmd.ExecuteNonQuery();
    }
}
