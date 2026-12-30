using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace VeneziaErp.Data;

/// <summary>
/// طبقة توافق SQL Server: كود البرنامج مكتوب مرة واحدة، والطبقة دي بتظبط الفروق وقت التنفيذ:
///   • النص العربي جوه الجملة بياخد N قبله (من غيرها SQL Server بيحوّله «؟؟؟؟»)
///   • LIMIT n → TOP n ، و || → +
///   • أي أمر جوه معاملة (Transaction) بيتربط بيها لوحده
///   • ExecuteScalar بيرجّع long/double زي SQLite (مش int/decimal/bool)
/// </summary>
public sealed class MsConn : DbConnection
{
    readonly SqlConnection _c; internal SqlTransaction? Tx;
    public MsConn(string cs) { _c = new SqlConnection(cs); }
    public override string ConnectionString { get => _c.ConnectionString; set => _c.ConnectionString = value!; }
    public override string Database => _c.Database; public override string DataSource => _c.DataSource; public override string ServerVersion => _c.ServerVersion; public override ConnectionState State => _c.State;
    public override void ChangeDatabase(string d) => _c.ChangeDatabase(d); public override void Open() => _c.Open(); public override void Close() => _c.Close();
    protected override DbTransaction BeginDbTransaction(IsolationLevel l) { Tx = l == IsolationLevel.Unspecified ? _c.BeginTransaction() : _c.BeginTransaction(l); return new MsTx(this, Tx); }
    protected override DbCommand CreateDbCommand() => new MsCmd(this, _c.CreateCommand()); protected override void Dispose(bool d) { if (d) { Tx?.Dispose(); Tx = null; _c.Dispose(); } base.Dispose(d); }

    sealed class MsTx : DbTransaction
    {
        readonly MsConn _o; readonly SqlTransaction _t; public MsTx(MsConn o, SqlTransaction t) { _o = o; _t = t; }
        public override IsolationLevel IsolationLevel => _t.IsolationLevel; protected override DbConnection DbConnection => _o;
        void End() { if (_o.Tx == _t) _o.Tx = null; } public override void Commit() { _t.Commit(); End(); } public override void Rollback() { _t.Rollback(); End(); } protected override void Dispose(bool d) { if (d) { _t.Dispose(); End(); } base.Dispose(d); }
    }
    sealed class MsCmd : DbCommand
    {
        readonly MsConn _o; readonly SqlCommand _m; string _t = ""; public MsCmd(MsConn o, SqlCommand m) { _o = o; _m = m; }
        [System.Diagnostics.CodeAnalysis.AllowNull] public override string CommandText { get => _t; set { _t = value ?? ""; _m.CommandText = Fix(_t); } }
        public override int CommandTimeout { get => _m.CommandTimeout; set => _m.CommandTimeout = value; } public override CommandType CommandType { get => _m.CommandType; set => _m.CommandType = value; } public override bool DesignTimeVisible { get; set; } public override UpdateRowSource UpdatedRowSource { get => _m.UpdatedRowSource; set => _m.UpdatedRowSource = value; }
        protected override DbConnection? DbConnection { get => _o; set { } } protected override DbParameterCollection DbParameterCollection => _m.Parameters; protected override DbTransaction? DbTransaction { get => null; set { } }
        SqlCommand Go() { _m.Transaction = _o.Tx; foreach (SqlParameter p in _m.Parameters) if (p.Value == null) p.Value = DBNull.Value; return _m; }
        public override void Cancel() => _m.Cancel(); public override void Prepare() { } protected override DbParameter CreateDbParameter() => _m.CreateParameter(); protected override void Dispose(bool d) { if (d) _m.Dispose(); base.Dispose(d); }
        public override int ExecuteNonQuery() => Go().ExecuteNonQuery(); protected override DbDataReader ExecuteDbDataReader(CommandBehavior b) => Go().ExecuteReader(b);
        public override object? ExecuteScalar() => Go().ExecuteScalar() switch { int i => (long)i, short i => (long)i, byte i => (long)i, bool b => b ? 1L : 0L, decimal d => d == decimal.Truncate(d) ? (long)d : (double)d, float f => (double)f, var v => v };
    }

    static readonly ConcurrentDictionary<string, string> Cache = new();
    public static string Fix(string sql) => Cache.GetOrAdd(sql, Rewrite);
    static string Rewrite(string s)
    {
        // النصوص بتتشال الأول عشان مانلمسش اللي جواها، وترجع بعد التعديل
        var lit = new List<string>(); s = Regex.Replace(s, @"N?'(?:[^']|'')*'", m => { string t = m.Value; lit.Add(t[0] != 'N' && t.Any(c => c > 127) ? "N" + t : t); return $"\u0001{lit.Count - 1}\u0002"; });
        if (s.Contains("||")) { s = Regex.Replace(s, @"(\u0001\d+\u0002)\s*\|\|\s*(\w+)(?![\w(])", "CONCAT($1,$2)"); s = s.Replace("||", "+"); }
        for (var m = Regex.Match(s, @"\s+LIMIT\s+(\d+)", RegexOptions.IgnoreCase); m.Success; m = Regex.Match(s, @"\s+LIMIT\s+(\d+)", RegexOptions.IgnoreCase))
        {
            int depth = 0, at = 0; for (int i = m.Index - 1; i >= 0; i--) { if (s[i] == ')') depth++; else if (s[i] == '(') { if (depth == 0) { at = i + 1; break; } depth--; } else if (s[i] == ';' && depth == 0) { at = i + 1; break; } }
            s = s.Remove(m.Index, m.Length); var sel = new Regex(@"SELECT(\s+DISTINCT)?", RegexOptions.IgnoreCase).Match(s, at); if (sel.Success) s = s.Insert(sel.Index + sel.Length, $" TOP {m.Groups[1].Value}");
        }
        return Regex.Replace(s, @"\u0001(\d+)\u0002", m => lit[int.Parse(m.Groups[1].Value)]);
    }
}
