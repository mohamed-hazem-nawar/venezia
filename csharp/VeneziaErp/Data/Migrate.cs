using System;
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;

namespace VeneziaErp.Data;

/// <summary>
/// نقل/دمج بيانات قاعدة SQLite محلية (جهاز كان شغّال لوحده) على القاعدة المتصلة حاليًا — نقل sales/migrate_data.py.
/// دمج ذكي: الجداول المرجعية (أصناف بالكود/عملاء بالاسم…) بتتعاد مش بتتكرر، والحركات بتتضاف وبتتربط بالأرقام الجديدة.
/// كله في Transaction واحدة؛ أي خطأ → مفيش حاجة بتتكتب.
/// </summary>
public static class Mig
{
    // المفتاح الطبيعي اللي بنميّز بيه السطر المكرر في الجداول المرجعية (نفس migrate_data.NATURAL_KEYS)
    static readonly Dictionary<string, string[]> NaturalKeys = new()
    {
        ["items"] = new[] { "code" },
        ["users"] = new[] { "username" },
        ["warehouses"] = new[] { "name" },
        ["stations"] = new[] { "code" },
        ["suppliers"] = new[] { "code" },
        ["employees"] = new[] { "code" },
        ["customers"] = new[] { "name" },
        // settings مفتاحه الأساسي هو key — بيتعامل معاه خاص (upsert)
    };

    public static string DefaultLocalDb() => Db.CurrentPath;
    public static string Describe() => Db.Describe();

    sealed class Tbl { public string Name = ""; public List<string> Cols = new(); public string Pk = ""; public Dictionary<string, string> Fk = new(); }

    static SqliteConnection OpenSource(string path)
    {
        if (!File.Exists(path)) throw new FinError("ملف قاعدة البيانات المحلي مش موجود: " + path);
        var c = new SqliteConnection($"Data Source={path};Mode=ReadOnly");
        c.Open();
        return c;
    }

    static List<string> SrcTables(SqliteConnection c)
    {
        var o = new List<string>();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name";
        using var r = cmd.ExecuteReader();
        while (r.Read()) o.Add(r.GetString(0));
        return o;
    }

    static Tbl Reflect(SqliteConnection c, string name)
    {
        var t = new Tbl { Name = name };
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = $"PRAGMA table_info(\"{name}\")";
            using var r = cmd.ExecuteReader();
            while (r.Read()) { string col = r.GetString(1); t.Cols.Add(col); if (!r.IsDBNull(5) && r.GetInt32(5) > 0) t.Pk = col; }
        }
        if (t.Pk == "" && t.Cols.Contains("id")) t.Pk = "id";
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = $"PRAGMA foreign_key_list(\"{name}\")";
            using var r = cmd.ExecuteReader();
            while (r.Read()) { string refTable = r.GetString(2), fromCol = r.GetString(3); t.Fk[fromCol] = refTable; }
        }
        return t;
    }

    // ترتيب الجداول بالاعتماديات (الجدول المرجعي قبل اللي بيشير له) — topo sort على رسم المفاتيح الأجنبية، مع تجاهل المرجع الذاتي
    static List<string> Ordered(Dictionary<string, Tbl> tbls)
    {
        var order = new List<string>(); var done = new HashSet<string>();
        void Visit(string n, HashSet<string> stack)
        {
            if (done.Contains(n) || !tbls.ContainsKey(n) || !stack.Add(n)) return;
            foreach (var dep in tbls[n].Fk.Values.Distinct()) if (dep != n && tbls.ContainsKey(dep)) Visit(dep, stack);
            if (done.Add(n)) order.Add(n);
        }
        foreach (var n in tbls.Keys.OrderBy(x => x)) Visit(n, new HashSet<string>());
        return order;
    }

    // أعمدة الجدول في القاعدة الوجهة (المتصلة حاليًا)
    static HashSet<string> TgtCols(Fin.Sess s, string table)
    {
        var o = new HashSet<string>();
        if (Db.IsMssql)
            foreach (var c in s.All("SELECT COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME=@t", r => r.GetString(0), ("t", table))) o.Add(c);
        else
            foreach (var c in s.All($"PRAGMA table_info(\"{table}\")", r => r.GetString(1))) o.Add(c);
        return o;
    }

    static bool TryLong(object? v, out long r)
    {
        r = 0; if (v == null || v is DBNull) return false;
        try { r = Convert.ToInt64(v); return true; } catch { return false; }
    }

    /// <summary>عدد السطور في كل جدول في الملف المحلي (الموجود في الوجهة كمان) — للمعاينة قبل النقل.</summary>
    public static Dictionary<string, long> Inspect(string path)
    {
        using var src = OpenSource(path);
        var o = new Dictionary<string, long>();
        using var s = new Fin.Sess();
        foreach (var t in SrcTables(src))
        {
            if (TgtCols(s, t).Count == 0) continue;                 // الجدول مش موجود في الوجهة
            using var cmd = src.CreateCommand(); cmd.CommandText = $"SELECT COUNT(*) FROM \"{t}\"";
            o[t] = Convert.ToInt64(cmd.ExecuteScalar() ?? 0L);
        }
        return o;
    }

    /// <summary>بينقل/يدمج SQLite المحلي على القاعدة المتصلة حاليًا. بيرجّع لكل جدول (المضاف، المعاد، الإجمالي). progress(جدول, i, total) اختيارية.</summary>
    public static Dictionary<string, (int Inserted, int Reused, int Total)> Merge(string path, Action<string, int, int>? progress = null)
    {
        if (!Db.IsMssql && Path.GetFullPath(Db.CurrentPath) == Path.GetFullPath(path))
            throw new FinError("مصدر البيانات هو نفسه القاعدة المتصلة — اختر ملف محلي مختلف.");
        using var src = OpenSource(path);
        var tbls = new Dictionary<string, Tbl>();
        foreach (var n in SrcTables(src)) tbls[n] = Reflect(src, n);
        var order = Ordered(tbls);

        var idmap = new Dictionary<string, Dictionary<long, long>>();  // جدول -> {رقم قديم: رقم جديد}
        var stats = new Dictionary<string, (int, int, int)>();

        using var s = new Fin.Sess(true);
        int ti = 0;
        foreach (var name in order)
        {
            ti++;
            idmap.TryAdd(name, new Dictionary<long, long>());
            var tgt = TgtCols(s, name);
            if (tgt.Count == 0) { stats[name] = (0, 0, 0); progress?.Invoke(name, ti, order.Count); continue; }
            var t = tbls[name];
            var common = t.Cols.Where(c => tgt.Contains(c)).ToList();   // الأعمدة المشتركة بس (لو السكيمة اختلفت)
            string pk = t.Pk;
            var fkmap = t.Fk;                                           // عمود -> الجدول المرجعي
            var selfFks = fkmap.Where(kv => kv.Value == name).Select(kv => kv.Key).ToHashSet();
            var nk = NaturalKeys.TryGetValue(name, out var k) ? k : null;

            var rows = new List<Dictionary<string, object?>>();
            using (var cmd = src.CreateCommand())
            {
                cmd.CommandText = $"SELECT * FROM \"{name}\"" + (pk != "" && t.Cols.Contains(pk) ? $" ORDER BY \"{pk}\"" : "");
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    var d = new Dictionary<string, object?>();
                    for (int i = 0; i < r.FieldCount; i++) { string col = r.GetName(i); if (t.Cols.Contains(col)) d[col] = r.IsDBNull(i) ? null : r.GetValue(i); }
                    rows.Add(d);
                }
            }

            int inserted = 0, reused = 0;
            var selfPatch = new List<(long NewId, string Col, long OldRef)>();
            foreach (var raw in rows)
            {
                var row = common.Where(raw.ContainsKey).ToDictionary(c => c, c => raw[c]);
                // 1) إعادة ربط المفاتيح الأجنبية (ماعدا الذاتية — بتتصلّح بعدين)
                foreach (var (col, refT) in fkmap)
                {
                    if (selfFks.Contains(col) || !row.TryGetValue(col, out var cv) || cv == null) continue;
                    if (idmap.TryGetValue(refT, out var m) && TryLong(cv, out var ov) && m.TryGetValue(ov, out var nv)) row[col] = nv;
                }
                // 2) جدول الإعدادات: upsert بالمفتاح key
                if (name == "settings")
                {
                    var keyVal = row.TryGetValue("key", out var kv2) ? kv2 : null;
                    if (s.One("SELECT [key] FROM settings WHERE [key]=@k", ("k", keyVal)) != null) reused++;
                    else { s.Insert(name, row.Select(kv => (kv.Key, kv.Value)).ToArray()); inserted++; }
                    continue;
                }
                long? oldId = (pk != "" && row.TryGetValue(pk, out var pv) && TryLong(pv, out var oi)) ? oi : null;
                // 3) دمج المرجعيات بالمفتاح الطبيعي: لو موجود → نعيد استخدام رقمه
                if (nk != null && nk.All(k2 => row.TryGetValue(k2, out var vv) && vv != null && (vv as string) != ""))
                {
                    var conds = string.Join(" AND ", nk.Select((k2, ix) => $"[{k2}]=@n{ix}"));
                    var ps = nk.Select((k2, ix) => ($"n{ix}", row[k2])).ToArray();
                    var ex = s.One($"SELECT [{pk}] FROM [{name}] WHERE {conds}", ps);
                    if (ex != null) { if (oldId != null && TryLong(ex, out var exi)) idmap[name][oldId.Value] = exi; reused++; continue; }
                }
                // 4) إضافة سطر جديد — نشيل الـ pk عشان الوجهة تدّي رقم، ونأجّل المفتاح الذاتي
                var ins = row.Where(kv => kv.Key != pk).ToDictionary(kv => kv.Key, kv => kv.Value);
                foreach (var col in selfFks) if (ins.ContainsKey(col)) ins[col] = null;
                long newId = s.Insert(name, ins.Select(kv => (kv.Key, kv.Value)).ToArray());
                if (oldId != null) idmap[name][oldId.Value] = newId;
                inserted++;
                foreach (var col in selfFks) if (raw.TryGetValue(col, out var orig) && orig != null && TryLong(orig, out var ol)) selfPatch.Add((newId, col, ol));
            }
            // 5) تصليح المراجع الذاتية
            foreach (var (newId, col, oldRef) in selfPatch)
                if (idmap[name].TryGetValue(oldRef, out var mapped)) s.Exec($"UPDATE [{name}] SET [{col}]=@v WHERE [{pk}]=@id", ("v", mapped), ("id", newId));

            stats[name] = (inserted, reused, rows.Count);
            progress?.Invoke(name, ti, order.Count);
        }
        s.Commit();
        return stats;
    }
}
