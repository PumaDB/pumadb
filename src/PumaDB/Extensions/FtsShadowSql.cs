using PumaDB.Values;

namespace PumaDB.Extensions;

internal sealed partial class FtsTable
{
    // Native FTS keeps an indexed array of shadow statements. ShadowStore
    // already retains the prepared programs; keep their immutable SQL here
    // too so per-row execution does not reconstruct identifiers/bind lists.
    private enum ShadowOperation { InsertContent,TotalSize }
    private string?[]? _shadowSqlText;
    private string ShadowSql(ShadowOperation operation)
    {
        CheckSqlName();_shadowSqlText??=new string?[2];
        return _shadowSqlText[(int)operation]??=BuildShadowSql(operation);
    }
    private string BuildShadowSql(ShadowOperation operation)
    {
        switch(operation)
        {
            case ShadowOperation.InsertContent:
                int columns=Config.Five?1+Enumerable.Range(0,Count).Count(c=>!Config.ContentlessUnindexed || !Config.Indexed[c])+(Config.Locale?Config.Indexed.Count(c=>c):0):Count+1+(Config.Language is null?0:1);
                string Bind(int i)=>!Config.Five && i>1 && i<=Count+1 && Config.Compress is not null?ShadowStore.Quote(Config.Compress)+"(?"+i+")":"?"+i;
                return "INSERT INTO "+ContentTable+" VALUES("+string.Join(',',Enumerable.Range(1,columns).Select(Bind))+")";
            case ShadowOperation.TotalSize:
                return "SELECT sz FROM "+Table("docsize")+" WHERE id=?1";
            default:throw new InvalidOperationException();
        }
    }
}
