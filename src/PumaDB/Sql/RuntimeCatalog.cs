using System.Collections.Frozen;

namespace PumaDB.Sql;

internal static partial class RuntimeCatalog
{
    internal sealed record PragmaInfo(string Name,int Flags,string[] Columns)
    {
        internal bool HasArgument=>(Flags&32)!=0;
        internal bool HasSchema=>(Flags&192)!=0;
        internal bool TableValued=>(Flags&48)!=0;
        internal string[] ResultColumns(bool hasValue)=>(Flags&2)!=0 || hasValue && (Flags&4)!=0?[]:Columns;
    }
    internal sealed record FunctionInfo(string Name,int Builtin,string Kind,string Encoding,int Arity,int Flags);
    private static readonly FrozenDictionary<string,PragmaInfo> ByName;
    static RuntimeCatalog()=>ByName=Pragmas.ToFrozenDictionary(p=>p.Name,StringComparer.OrdinalIgnoreCase);
    internal static PragmaInfo? Pragma(string name)=>ByName.GetValueOrDefault(name);
    // This reports the managed build. Native option aliases are retained where
    // their meaning survives; FTS3's public alias and native pointer ABI do not.
    internal static readonly string[] CompileOptions=["DEFAULT_AUTOVACUUM=0","DEFAULT_CACHE_SIZE=-2000","DEFAULT_FOREIGN_KEYS=0","DEFAULT_MMAP_SIZE=0","DEFAULT_PAGE_SIZE=4096","DEFAULT_RECURSIVE_TRIGGERS=0","DEFAULT_SYNCHRONOUS=2","DEFAULT_WAL_AUTOCHECKPOINT=1000","ENABLE_FTS4","ENABLE_FTS5","ENABLE_MATH_FUNCTIONS","ENABLE_PERCENTILE","ENABLE_RTREE","MAX_ATTACHED=10","MAX_COLUMN=2000","MAX_FUNCTION_ARG=1000","MAX_LENGTH=1000000000","MAX_VARIABLE_NUMBER=32766","MAX_WORKER_THREADS=8","OMIT_LOAD_EXTENSION","OMIT_SHARED_CACHE","PUMADB_MANAGED","TEMP_STORE=1","THREADSAFE=1"];
    internal static bool CompileOptionUsed(string name)
    {
        if(name.StartsWith("SQLITE_",StringComparison.OrdinalIgnoreCase))name=name[7..];
        return CompileOptions.Any(option=>option.Equals(name,StringComparison.OrdinalIgnoreCase) || option.StartsWith(name+"=",StringComparison.OrdinalIgnoreCase));
    }
}
