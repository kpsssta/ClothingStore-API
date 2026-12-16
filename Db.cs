using System.Runtime.InteropServices;
using System.Globalization;
using Row = System.Collections.Generic.Dictionary<string,object?>;

// SQLite поставляется с Windows. Значения связываются с параметрами по позиции.
internal sealed class Db : IDisposable
{
    const string Lib = "sqlite3";
    static Db() => NativeLibrary.SetDllImportResolver(typeof(Db).Assembly,
        (name, _, _) => name == Lib && OperatingSystem.IsWindows() ? NativeLibrary.Load("winsqlite3.dll") : IntPtr.Zero);
    [DllImport(Lib)] static extern int sqlite3_open16([MarshalAs(UnmanagedType.LPWStr)] string name, out IntPtr db);
    [DllImport(Lib)] static extern int sqlite3_close(IntPtr db);
    [DllImport(Lib)] static extern int sqlite3_prepare16_v2(IntPtr db,[MarshalAs(UnmanagedType.LPWStr)] string sql,int len,out IntPtr stmt,IntPtr tail);
    [DllImport(Lib)] static extern int sqlite3_bind_text16(IntPtr stmt,int n,[MarshalAs(UnmanagedType.LPWStr)] string value,int len,IntPtr destructor);
    [DllImport(Lib)] static extern int sqlite3_step(IntPtr stmt);
    [DllImport(Lib)] static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport(Lib)] static extern int sqlite3_column_count(IntPtr stmt);
    [DllImport(Lib)] static extern int sqlite3_column_type(IntPtr stmt,int n);
    [DllImport(Lib)] static extern long sqlite3_column_int64(IntPtr stmt,int n);
    [DllImport(Lib)] static extern double sqlite3_column_double(IntPtr stmt,int n);
    [DllImport(Lib)] static extern IntPtr sqlite3_column_text16(IntPtr stmt,int n);
    [DllImport(Lib)] static extern IntPtr sqlite3_column_name16(IntPtr stmt,int n);
    [DllImport(Lib)] static extern IntPtr sqlite3_errmsg16(IntPtr db);
    [DllImport(Lib)] static extern int sqlite3_changes(IntPtr db);
    [DllImport(Lib)] static extern long sqlite3_last_insert_rowid(IntPtr db);
    readonly IntPtr db;
    public int Changed => sqlite3_changes(db);
    public long Id => sqlite3_last_insert_rowid(db);
    public Db(string file)
    {
        Check(sqlite3_open16(file,out db));
        Run("PRAGMA foreign_keys=ON");
        Run("PRAGMA busy_timeout=5000");
    }
    void Check(int code)
    {
        if(code != 0) throw new InvalidOperationException(Marshal.PtrToStringUni(sqlite3_errmsg16(db)));
    }
    public List<Row> Run(string sql, params object[] args)
    {
        Check(sqlite3_prepare16_v2(db, sql,-1,out var stmt,IntPtr.Zero));
        try
        {
            for(int i=0;i<args.Length;i++)
                Check(sqlite3_bind_text16(stmt,i+1,Convert.ToString(args[i],CultureInfo.InvariantCulture)!, -1,new IntPtr(-1)));
            List<Row> result = [];
            int rc;
            while((rc=sqlite3_step(stmt))==100)
            {
                Row row = new();
                for(int i=0;i<sqlite3_column_count(stmt);i++)
                    row[Marshal.PtrToStringUni(sqlite3_column_name16(stmt,i))!] = sqlite3_column_type(stmt,i) switch
                    {
                        1 => sqlite3_column_int64(stmt,i),
                        2 => sqlite3_column_double(stmt,i),
                        5 => null,
                        _ => Marshal.PtrToStringUni(sqlite3_column_text16(stmt,i))
                    };
                result.Add(row);
            }
            if(rc!=101) Check(rc);
            return result;
        }
        finally { sqlite3_finalize(stmt); }
    }
    public void Atomic(Action action)
    {
        Run("BEGIN IMMEDIATE");
        try { action(); Run("COMMIT"); }
        catch { Run("ROLLBACK"); throw; }
    }
    public void Dispose() => sqlite3_close(db);
}
