using System.Globalization;

namespace VeneziaErp.Data;

/// <summary>تنبيه المدير بأي تعديل في بيانات العملاء والوكلاء: مين وإمتى وأنهي خانة وكانت إيه وبقت إيه (طلب المستخدم 1-1-2027).</summary>
public static partial class Fin
{
    public static partial class Sa
    {
        static readonly (string Col, string Label)[] CWatched = { ("old_code", "الكود"), ("name", "الاسم"), ("nickname", "اسم الشهرة"), ("tax_id", "الرقم الضريبي / القومي"), ("receiver_type", "نوع المستلم"), ("country", "الدولة"), ("governorate", "المحافظة / المدينة"), ("address", "العنوان"), ("phone", "التليفون"), ("notes", "ملاحظات"), ("since", "عميل منذ"), ("credit_limit", "حد الائتمان"), ("active", "الحالة"), ("extra", "خانات إضافية") };
        /// <summary>صورة العملاء قبل التعديل (null = كلهم، للاستيراد والجماعي).</summary>
        internal static Dictionary<long, string[]> CustSnap(Sess s, IEnumerable<long>? ids = null)
        {
            if (ids != null && !ids.Any()) return new(); string V(System.Data.Common.DbDataReader r, int i, string c) => c == "credit_limit" ? (r.IsDBNull(i) ? 0 : r.Dbl(i)).ToString("#,0.##", CultureInfo.InvariantCulture) : c == "active" ? r.Lng(i) != 0 ? "نشط" : "موقوف" : c == "receiver_type" ? RTypes.GetValueOrDefault(r.Str(i), r.Str(i)) : c == "extra" ? string.Join("، ", Extra(r.Str(i)).Where(x => x.Value != "").Select(x => $"{x.Key}: {x.Value}")) : r.Str(i);
            return s.All("SELECT id," + string.Join(",", CWatched.Select(w => w.Col)) + " FROM customers" + (ids == null ? "" : " WHERE id IN " + In(ids)), r => (r.Lng(0), CWatched.Select((w, i) => V(r, i + 1, w.Col)).ToArray())).ToDictionary(x => x.Item1, x => x.Item2);
        }
        /// <summary>سطر لكل خانة اتغيّرت، وسطر للعميل الجديد أو الممسوح.</summary>
        internal static void CustDiff(Sess s, Dictionary<long, string[]> a, Dictionary<long, string[]> b, string user)
        {
            var now = DateTime.Now; void Add(long id, string[] v, string act, string f, string o, string n) => s.Insert("customer_changes", ("at", now), ("customer_id", id), ("name", Cut(v[1], 200)), ("action", act), ("field", f), ("old_value", Cut(o, 300)), ("new_value", Cut(n, 300)), ("user", Cut(user, 60)));
            foreach (var (id, n) in b) if (!a.TryGetValue(id, out var o)) Add(id, n, "جديد", "", "", ""); else for (int i = 0; i < n.Length; i++) if (n[i] != o[i]) Add(id, n, "تعديل", CWatched[i].Label, o[i], n[i]);
            foreach (var (id, o) in a) if (!b.ContainsKey(id)) Add(id, o, "اتمسح", "", "", "");
        }
        const string CNM = "id:i at:t customer_id:i name action field old new user", CNS = "SELECT id,at,customer_id,name,action,field,old_value,new_value,[user] FROM customer_changes";
        static string CSeenKey => $"cust_seen_{Session.Current?.Id}"; static long CSeen() => long.TryParse(Setting(CSeenKey), out var n) ? n : 0;
        /// <summary>اللي المدير لسه ماشافوش من تعديلات غيره (للمدير بس).</summary>
        public static List<Row> CustNews() { if (Session.Current is not { IsAdmin: true } u) return new(); using var s = new Sess(); return Rs(s, CNM, CNS + " WHERE id>@seen AND [user]<>@me ORDER BY id DESC" + Top(3000), ("seen", CSeen()), ("me", u.Username)); }
        /// <summary>السجل كله: لعميل واحد (id) أو لكل العملاء.</summary>
        public static List<Row> CustLog(long id = 0) { using var s = new Sess(); return Rs(s, CNM, CNS + (id != 0 ? " WHERE customer_id=@i" : "") + " ORDER BY id DESC" + Top(3000), ("i", id)); }
        public static string CustNewsText(Row r) => r.S("action") == "تعديل" ? $"{r.S("field")}: {(r.S("old") == "" ? "فاضي" : r.S("old"))} ← {(r.S("new") == "" ? "فاضي" : r.S("new"))} ({r.S("user")})" : $"{(r.S("action") == "جديد" ? "عميل جديد" : "اتمسح")} ({r.S("user")})";
        public static void CustSeen(long upTo) => SetSetting(CSeenKey, Math.Max(upTo, CSeen()).ToString());
    }
}
