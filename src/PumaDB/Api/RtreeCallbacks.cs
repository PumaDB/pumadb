using PumaDB.Core;
using PumaDB.Extensions;
using PumaDB.Values;

namespace PumaDB.Api;

public enum RtreeWithin { Outside=0,Partly=1,Fully=2 }
public delegate bool RtreeGeometryCallback(RtreeGeometryContext context,ReadOnlySpan<double> coordinates);
public delegate void RtreeQueryCallback(RtreeQueryContext context,ReadOnlySpan<double> coordinates);
public class RtreeGeometryContext
{
    public object? UserData {get;internal init;}
    public IReadOnlyList<SqlValue> Parameters {get;internal init;}=[];
    public object? QueryData {get;set;}
    public Action<object?>? DestroyQueryData {get;set;}
}
public sealed class RtreeQueryContext:RtreeGeometryContext
{
    public long RowId {get;internal set;}
    public int Level {get;internal set;}
    public int MaximumLevel {get;internal set;}
    internal int[] QueueCounts=[];
    /// <summary>Current queued entries at each tree level; valid during the callback.</summary>
    public ReadOnlySpan<int> QueuedByLevel=>QueueCounts.AsSpan(0,Math.Min(QueueCounts.Length,MaximumLevel+1));
    public double ParentScore {get;internal set;}
    public RtreeWithin ParentWithin {get;internal set;}
    public double Score {get;set;}
    public RtreeWithin Within {get;set;}=RtreeWithin.Partly;
}
internal sealed class RtreeCallbackBinding(Database database,RtreeGeometryCallback? geometry,RtreeQueryCallback? query,object? userData)
{
    internal bool Active=true;
    internal Database Database=database;
    internal object? UserData=userData;
    internal void Evaluate(RtreeQueryContext context,ReadOnlySpan<double> coordinates)
    {
        if(!Active)throw new EngineException(ResultCode.Error,"RTREE callback registration has expired");
        try
        {
            Database.CallbackDepth++;
            if(geometry is not null){context.Within=geometry(context,coordinates)?RtreeWithin.Fully:RtreeWithin.Outside;context.Score=0;}
            else query!(context,coordinates);
        }
        catch(Exception e)when(!Database.IsEngineFailure(e)){throw new EngineException(ResultCode.Error,"RTREE callback failed: "+e.Message,e);}
        finally{Database.CallbackDepth--;}
        if(context.Within is <RtreeWithin.Outside or >RtreeWithin.Fully || double.IsNaN(context.Score))throw new EngineException(ResultCode.Error,"invalid RTREE query result");
        context.Score=Math.Max(0,context.Score);
    }
}
internal sealed record RtreeMatch(RtreeCallbackBinding Binding,SqlValue[] Arguments);
public sealed partial class Database
{
    public CallbackRegistration RegisterRtreeGeometry(string name,RtreeGeometryCallback callback,object? userData=null,Action<object?>? destroy=null)
    {ArgumentNullException.ThrowIfNull(callback);return RegisterRtreeCallback(name,new(this,callback,null,userData),destroy);}
    public CallbackRegistration RegisterRtreeQuery(string name,RtreeQueryCallback callback,object? userData=null,Action<object?>? destroy=null)
    {ArgumentNullException.ThrowIfNull(callback);return RegisterRtreeCallback(name,new(this,null,callback,userData),destroy);}
    private CallbackRegistration RegisterRtreeCallback(string name,RtreeCallbackBinding binding,Action<object?>? destroy)
        =>RegisterScalar(name,-1,(c,a)=>{var args=new SqlValue[a.Length];for(int i=0;i<a.Length;i++)args[i]=a[i].OwnedCopy();c.SetObject(new RtreeMatch(binding,args));},
            FunctionFlags.None,binding.UserData,_=>{binding.Active=false;destroy?.Invoke(binding.UserData);});
}
