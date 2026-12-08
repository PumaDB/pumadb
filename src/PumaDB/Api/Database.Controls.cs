using PumaDB.Core;
using PumaDB.Storage;

namespace PumaDB.Api;

public enum DatabaseSetting
{
    ForeignKeys, Triggers, Views, Defensive, TrustedSchema, WritableSchema, QueryPlannerStability,
    ReverseScanOrder, AttachCreate, AttachWrite, Comments, CheckpointOnClose, QueryOnly, RecursiveTriggers
}
public enum DatabaseStatus { CacheBytes, SchemaObjects, PreparedStatements, ActiveStatements, Changes, TotalChanges, DeferredForeignKeys, TemporarySpillBytes }
public readonly record struct StatusValue(long Current, long HighWater, string Unit);
public enum FileControl { DataVersion, HasMoved, MmapBytes, PersistentWal, VfsName, LockState, ReservedBytes, ExternalReader }
public readonly record struct FileControlResult(ResultCode Code, long Value = 0, string? Text = null);

public sealed partial class Database
{
    internal bool TriggersEnabled=true, ViewsEnabled=true, AttachCreateEnabled=true, AttachWriteEnabled=true, CommentsEnabled=true;
    private readonly Dictionary<DatabaseStatus,long> _statusPeaks=[];
    public bool Configure(DatabaseSetting setting, bool? value = null)
    {
        lock(Gate)
        {
            CheckOpen();CheckCallbackAccess();
            bool current=setting switch
            {
                DatabaseSetting.ForeignKeys=>ForeignKeys,DatabaseSetting.Triggers=>TriggersEnabled,DatabaseSetting.Views=>ViewsEnabled,
                DatabaseSetting.Defensive=>_defensive,DatabaseSetting.TrustedSchema=>_trustedSchema,DatabaseSetting.WritableSchema=>WritableSchema,
                DatabaseSetting.QueryPlannerStability=>_queryPlannerStability,DatabaseSetting.ReverseScanOrder=>ReverseUnorderedSelects,
                DatabaseSetting.AttachCreate=>AttachCreateEnabled,DatabaseSetting.AttachWrite=>AttachWriteEnabled,DatabaseSetting.Comments=>CommentsEnabled,
                DatabaseSetting.CheckpointOnClose=>Main.Pager.Options.CheckpointOnClose,DatabaseSetting.QueryOnly=>QueryOnly,DatabaseSetting.RecursiveTriggers=>RecursiveTriggers,
                _=>throw new ArgumentOutOfRangeException(nameof(setting))
            };
            if(value is not bool next)return current;
            switch(setting)
            {
                case DatabaseSetting.ForeignKeys:ForeignKeys=next;break;
                case DatabaseSetting.Triggers:TriggersEnabled=next;break;
                case DatabaseSetting.Views:ViewsEnabled=next;break;
                case DatabaseSetting.Defensive:Defensive=next;break;
                case DatabaseSetting.TrustedSchema:TrustedSchema=next;break;
                case DatabaseSetting.WritableSchema:WritableSchema=next;foreach(var schema in Schemas.Values)schema.IgnoreMalformedSql=next&&!Defensive;break;
                case DatabaseSetting.QueryPlannerStability:_queryPlannerStability=next;break;
                case DatabaseSetting.ReverseScanOrder:ReverseUnorderedSelects=next;break;
                case DatabaseSetting.AttachCreate:AttachCreateEnabled=next;break;
                case DatabaseSetting.AttachWrite:AttachWriteEnabled=next;break;
                case DatabaseSetting.Comments:CommentsEnabled=next;break;
                case DatabaseSetting.CheckpointOnClose:foreach(var schema in Schemas.Values)schema.Pager.Configure(schema.Pager.Options with{CheckpointOnClose=next});break;
                case DatabaseSetting.QueryOnly:QueryOnly=next;break;
                case DatabaseSetting.RecursiveTriggers:RecursiveTriggers=next;break;
            }
            InvalidateRegistrations();return next;
        }
    }
    public StatusValue GetStatus(DatabaseStatus status, bool resetHighWater = false)
    {
        lock(Gate)
        {
            CheckOpen();var statements=GetStatements();
            long current=status switch
            {
                DatabaseStatus.CacheBytes=>Schemas.Values.Sum(s=>s.Pager.CachedBytes),DatabaseStatus.SchemaObjects=>Schemas.Values.Sum(s=>s.Catalog?.Entries.Count??0),
                DatabaseStatus.PreparedStatements=>statements.Count,DatabaseStatus.ActiveStatements=>statements.Count(s=>s.Busy),DatabaseStatus.Changes=>Changes,DatabaseStatus.TotalChanges=>TotalChanges,
                DatabaseStatus.TemporarySpillBytes=>statements.Sum(s=>s.GetStatus(StatementStatus.SpillBytes)),DatabaseStatus.DeferredForeignKeys=>HasDeferredForeignKeyViolation()?1:0,
                _=>throw new ArgumentOutOfRangeException(nameof(status))
            };
            long peak=Math.Max(_statusPeaks.GetValueOrDefault(status),current);_statusPeaks[status]=resetHighWater?current:peak;
            return new(current,peak,status is DatabaseStatus.CacheBytes or DatabaseStatus.TemporarySpillBytes?"bytes (sampled high-water)":"count (sampled high-water)");
        }
    }
    private bool HasDeferredForeignKeyViolation()
    {try{ValidateForeignKeys(true,true);return false;}catch(EngineException e)when(e.Code==ResultCode.ConstraintForeignKey){return true;}}
    public FileControlResult ControlFile(FileControl control, long? value = null, string schema = "main")
    {
        lock(Gate)
        {
            try
            {
                CheckOpen();var databaseSchema=Schema(schema);var pager=databaseSchema.Pager;
                switch(control)
                {
                    // sqlite3PagerDataVersion includes this connection's commits and
                    // observes peer changes only after a real read transaction.
                    case FileControl.DataVersion:return new(ResultCode.Ok,unchecked((long)pager.ExternalDataVersion+pager.CommitSequence));
                    case FileControl.HasMoved:return new(ResultCode.Ok,pager.HasMoved?1:0);
                    case FileControl.MmapBytes:long old=pager.Options.DatabaseMmapBytes;if(value>=0)pager.Configure(pager.Options with{DatabaseMmapBytes=Math.Min(0x7fff0000,value.Value)});return new(ResultCode.Ok,old);
                    case FileControl.PersistentWal:bool prior=pager.Options.PersistentWal;if(value is not null)pager.Configure(pager.Options with{PersistentWal=value!=0});return new(ResultCode.Ok,prior?1:0);
                    case FileControl.VfsName:return new(ResultCode.Ok,Text:(Options.Vfs??PumaDB.Platform.PlatformVfs.Default).GetType().Name);
                    case FileControl.LockState:return new(ResultCode.Ok,(int)pager.TransactionState);
                    case FileControl.ReservedBytes:
                        // main.c records the request without reinterpreting existing
                        // pages. vacuum.c applies the larger of wanted/current reserve.
                        using(var page=pager.ReadPage(1))
                        {
                            int reserve=Math.Max(page.Span[20],databaseSchema.RequestedReservedBytes);
                            if(value is >=0 and <=255)databaseSchema.RequestedReservedBytes=(byte)value.Value;
                            return new(ResultCode.Ok,reserve);
                        }
                    case FileControl.ExternalReader:return pager.HasExternalReaders is bool external
                        ?new(ResultCode.Ok,external?1:0):new(ResultCode.NotFound);
                    default:return new(ResultCode.NotFound);
                }
            }
            catch(Exception e)when(IsEngineFailure(e)){return new(Capture(e));}
        }
    }
}
