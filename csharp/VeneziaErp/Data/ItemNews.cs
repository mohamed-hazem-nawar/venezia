using System.Globalization;

namespace VeneziaErp.Data;

/// <summary>تنبيه المبيعات والتصدير لبعض: أي صنف يتضاف/يتعدّل/يتوقف من ناحية يظهر جرس للناحية التانية والصف بيتلوّن (طلب المستخدم 31-12-2026).</summary>
public static partial class Fin
{
    public static partial class Sa
    {
        public const string SideSales = "sales", SideExport = "export"; /// <summary>الناحية اللي بتتعدّل منها الأصناف دلوقتي (شاشة المبيعات ولا التصدير).</summary>
        public static string ItemSide = SideSales; public static string SideName(string s) => s == SideExport ? "التصدير" : "المبيعات";
        static readonly (string Col, string Label)[] Watched = { ("code", "الكود"), ("gs1", "GS1"), ("name", "الاسم"), ("size", "المقاس"), ("kind", "النوع"), ("sorting", "الفرز"), ("pricing_spec", "مواصفات التسعير"), ("color", "اللون"), ("meters_per_box", "م²/كرتونة"), ("active", "الحالة") };
        /// <summary>صورة الأصناف قبل التعديل (null = كلها، للاستيراد).</summary>
        internal static Dictionary<long, string[]> ItemSnap(Sess s, IEnumerable<long>? ids = null)
        {
            if (ids != null && !ids.Any()) return new(); string V(System.Data.Common.DbDataReader r, int i, string c) => c == "meters_per_box" ? (r.IsDBNull(i) ? 0 : r.Dbl(i)).ToString("0.###", CultureInfo.InvariantCulture) : c == "active" ? r.Lng(i) != 0 ? "نشط" : "معطل" : r.Str(i);
            return s.All("SELECT id," + string.Join(",", Watched.Select(w => w.Col)) + " FROM items" + (ids == null ? "" : " WHERE id IN " + In(ids)), r => (r.Lng(0), Watched.Select((w, i) => V(r, i + 1, w.Col)).ToArray())).ToDictionary(x => x.Item1, x => x.Item2);
        }
        /// <summary>الفرق بين الصورتين بيتسجّل: سطر لكل خانة اتغيّرت، وسطر للصنف الجديد أو الممسوح.</summary>
        internal static void ItemDiff(Sess s, Dictionary<long, string[]> a, Dictionary<long, string[]> b, string user, string? side = null)
        {
            side ??= ItemSide; var now = DateTime.Now; void Add(long id, string[] v, string act, string f, string o, string n) => s.Insert("item_changes", ("at", now), ("item_id", id), ("code", Cut(v[0], 40)), ("name", Cut(v[2], 200)), ("side", side), ("action", act), ("field", f), ("old_value", Cut(o, 200)), ("new_value", Cut(n, 200)), ("user", Cut(user, 60)));
            foreach (var (id, n) in b) if (!a.TryGetValue(id, out var o)) Add(id, n, "جديد", "", "", ""); else for (int i = 0; i < n.Length; i++) if (n[i] != o[i]) Add(id, n, "تعديل", Watched[i].Label, o[i], n[i]);
            foreach (var (id, o) in a) if (!b.ContainsKey(id)) Add(id, o, "اتمسح", "", "", "");
        }
        static string SeenKey => $"item_seen_{Session.Current?.Id}";
        static long Seen() => long.TryParse(Setting(SeenKey), out var n) ? n : 0;
        /// <summary>اللي اليوزر الحالي لسه ماشافوش: المبيعات تشوف تعديلات التصدير، والتصدير تعديلات المبيعات، والمدير الاتنين.</summary>
        public static List<Row> ItemNews()
        {
            var u = Session.Current; if (u == null) return new(); bool ex = Session.Has("export_sales"), lo = Session.Has("cash_sales") || Session.Has("permits") && !ex || Session.Has("price_bulk"); if (!ex && !lo) return new();
            var w = new W().And("id>@seen", ("seen", Seen())); if (!u.IsAdmin) { w.And("[user]<>@me", ("me", u.Username)); if (!(ex && lo)) w.And("side=@sd", ("sd", ex ? SideSales : SideExport)); }
            using var s = new Sess(); return Rs(s, "id:i at:t item_id:i code name side action field old new user", "SELECT id,at,item_id,code,name,side,action,field,old_value,new_value,[user] FROM item_changes" + w.Sql + " ORDER BY id DESC" + Top(3000), w.Ps);
        }
        public static string NewsText(Row r) => (r.S("action") == "تعديل" ? $"{r.S("field")}: {(r.S("old") == "" ? "فاضي" : r.S("old"))} ← {(r.S("new") == "" ? "فاضي" : r.S("new"))}" : r.S("action") == "جديد" ? "صنف جديد" : "اتمسح") + $" ({r.S("user")} — {SideName(r.S("side"))})";
        /// <summary>رقم الصنف ← نص التغييرات (للتلوين وعمود «آخر تغيير»).</summary>
        public static Dictionary<long, string> NewsByItem() => ItemNews().GroupBy(r => r.L("item_id")).ToDictionary(g => g.Key, g => string.Join(" | ", g.Take(4).Select(NewsText)));
        public static void NewsSeen(long upTo) => SetSetting(SeenKey, Math.Max(upTo, Seen()).ToString());
    }
}
