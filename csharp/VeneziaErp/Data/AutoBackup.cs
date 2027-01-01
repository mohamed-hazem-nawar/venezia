using Microsoft.Data.Sqlite;

namespace VeneziaErp.Data;

/// <summary>نسخة احتياطية أوتوماتيك كل يوم — نقل sales/autobackup.py (نفس مفاتيح الإعدادات).
/// محلي: نسخة سليمة والبرنامج شغال، ويتشال اللي أقدم من عدد الأيام. SQL Server: أمر BACKUP على فولدر على السيرفر نفسه.
/// أول جهاز يفتح البرنامج في اليوم هو اللي بيعملها، وكل جهاز بيشيك كل ساعة.</summary>
public static class AutoBackup
{
    public static string Folder() { string d = Fin.Setting("backup_dir"); return d != "" ? d : Path.Combine(Path.GetDirectoryName(Db.CurrentPath)!, "backups"); }
    public static int KeepDays() => int.TryParse(Fin.Setting("backup_keep"), out int n) ? Math.Max(1, n) : 30;
    public static bool On => Fin.Setting("backup_auto", "1") is "1" or "";
    public static (string Last, string File, string Err) Status() => (Fin.Setting("backup_last"), Fin.Setting("backup_last_file"), Fin.Setting("backup_last_err"));
    public static bool Due() { string l = Fin.Setting("backup_last"); return On && (l.Length < 10 || l[..10] != DateTime.Now.ToString("yyyy-MM-dd")); }
    static readonly object Gate = new();

    public static string RunNow(string who = "")
    {
        lock (Gate)
        {
            string stamp = DateTime.Now.ToString("yyyy-MM-dd_HHmm"), o;
            try
            {
                if (Db.IsMssql)
                {
                    string d = Fin.Setting("backup_dir_server"); if (d == "") throw new FinError("حدد فولدر النسخ على السيرفر (الـ IT) من الإعدادات — SQL Server بيكتب النسخة على السيرفر نفسه");
                    using var c = Db.Open(); string name = c.Database; o = d.TrimEnd('\\', '/') + (d.Contains('/') && !d.Contains('\\') ? "/" : "\\") + $"{name}_{stamp}.bak"; using var k = c.CreateCommand(); k.CommandTimeout = 1800;
                    k.CommandText = $"BACKUP DATABASE [{name.Replace("]", "]]")}] TO DISK = @p WITH COPY_ONLY, INIT, NAME = @n"; var p = k.CreateParameter(); p.ParameterName = "@p"; p.Value = o; k.Parameters.Add(p); var n = k.CreateParameter(); n.ParameterName = "@n"; n.Value = "Venezia " + stamp; k.Parameters.Add(n); k.ExecuteNonQuery();
                }
                else
                {
                    string d = Folder(); Directory.CreateDirectory(d); o = Path.Combine(d, $"venezia_{stamp}.db"); string tmp = o + ".tmp"; if (File.Exists(tmp)) File.Delete(tmp);
                    using (var s = new SqliteConnection($"Data Source={Db.CurrentPath};Mode=ReadOnly;Pooling=False")) using (var t = new SqliteConnection($"Data Source={tmp};Pooling=False"))
                    { s.Open(); t.Open(); s.BackupDatabase(t); using var q = t.CreateCommand(); q.CommandText = "PRAGMA quick_check"; if (q.ExecuteScalar() as string != "ok") throw new FinError("النسخة طلعت مش سليمة"); }
                    File.Move(tmp, o, true); Prune(d);
                }
                foreach (var (k, v) in new[] { ("backup_last", DateTime.Now.ToString("yyyy-MM-dd HH:mm")), ("backup_last_file", o), ("backup_last_err", ""), ("backup_by", who) }) Fin.SetSetting(k, v); return o;
            }
            catch (Exception e) { string m = $"{DateTime.Now:yyyy-MM-dd HH:mm} — {e.Message}"; try { Fin.SetSetting("backup_last_err", m.Length > 400 ? m[..400] : m); } catch { } throw; }
        }
    }
    /// <summary>بيمسح نسخ البرنامج ده بس (venezia_التاريخ.db) اللي أقدم من عدد الأيام.</summary>
    static void Prune(string d)
    {
        var limit = DateTime.Now.AddDays(-KeepDays());
        foreach (var f in Directory.GetFiles(d, "venezia_*.db")) if (System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(f), @"^venezia_\d{4}-\d\d-\d\d_\d{4}\.db$") && File.GetLastWriteTime(f) < limit) try { File.Delete(f); } catch (IOException) { }
    }
    /// <summary>بعد الفتح بشوية وكل ساعة: نسخة لو النهارده لسه مالوش. الفشل بيتسجل ويبان في الإعدادات.</summary>
    public static string? Tick(string who = "") { try { return Due() ? RunNow(who == "" ? "أوتوماتيك" : who) : null; } catch { return null; } }
}
