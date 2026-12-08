using System.Globalization;
using System.Text;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Json;

internal sealed class JsonTableModule(bool recursive,bool binary):VirtualTableModule
{
    private static readonly SqlValue[] TypeValues=JsonBinary.TypeNames.Select(SqlValue.FromText).ToArray();
    public override bool EponymousOnly=>true;
    internal static bool TryCreate(string name,out VirtualTableModule? module)
    {module=name.ToLowerInvariant() switch{"json_each"=>new JsonTableModule(false,false),"json_tree"=>new JsonTableModule(true,false),"jsonb_each"=>new JsonTableModule(false,true),"jsonb_tree"=>new JsonTableModule(true,true),_=>null};return module is not null;}
    public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)=>new Table(context.Database,recursive,binary);
    private sealed class Table(Database database,bool recursive,bool binary):VirtualTable
    {
        internal override bool UsesManagedCallbacks=>false;
        internal override bool ReuseCursor=>true;
        internal override bool FilterLocalRowIds=>true;
        public override string Declaration=>"CREATE TABLE x(key,value,type,atom,id,parent,fullkey,path,json HIDDEN,root HIDDEN)";
        public override bool Innocuous=>true;
        public override void BestIndex(VirtualIndexInfo info)
        {
            // jsonEachBestIndex: rowids increase along both flat and recursive
            // traversals, including filtered cursors. Other orders still sort.
            if(info.OrderBy.Count==1 && info.OrderBy[0].Column==-1 && !info.OrderBy[0].Descending)info.OrderByConsumed=true;
            VirtualConstraint? json=null,root=null;bool unusableJson=false,unusableRoot=false;
            foreach(var c in info.Constraints)if(c.Column is 8 or 9 && c.Operator==VirtualConstraintOperator.Equal)
            {if(!c.Usable){if(c.Column==8)unusableJson=true;else unusableRoot=true;}else if(c.Column==8)json=c;else root=c;}
            if(json is null && unusableJson || root is null && unusableRoot)throw new EngineException(ResultCode.Constraint,"JSON table constraint is not usable");
            if(json is null){info.IndexNumber=0;info.EstimatedCost=1e99;return;}
            info.IndexString=(info.ColumnsUsed&((1UL<<6)|(1UL<<7)))!=0?"paths":"";
            json.ArgumentIndex=1;json.Omit=true;info.IndexNumber=1;info.EstimatedCost=1;info.EstimatedRows=25;
            if(root is not null){root.ArgumentIndex=2;root.Omit=true;info.IndexNumber=3;}
            int argument=root is null?2:3;
            foreach(var c in info.Constraints)
                if(c.Column==0 && c.Usable && !c.IsIn && c.Operator==VirtualConstraintOperator.Equal && c.Collation.Equals("BINARY",StringComparison.OrdinalIgnoreCase))
                {c.ArgumentIndex=argument++;c.Omit=true;info.IndexNumber|=4;break;}
            foreach(var c in info.Constraints)
                if(c.Column==6 && c.Usable && !c.IsIn && c.Operator==VirtualConstraintOperator.Equal && c.Collation.Equals("BINARY",StringComparison.OrdinalIgnoreCase))
                {c.ArgumentIndex=argument;c.Omit=true;info.IndexNumber|=8;info.IndexString="paths";break;}
        }
        public override VirtualTableCursor Open()=>new Cursor(database,recursive,binary);
    }
    private readonly record struct Entry(int Head,int Value,SqlValue Key,int? Parent,string FullKey,string Path);
    private sealed class Cursor(Database database,bool recursive,bool binary):ReusableVirtualTableCursor
    {
        private JsonBinary? _doc;
        // jsonEachNext keeps byte offsets and a parent stack. No recursive
        // enumerator (or child row object) is needed to walk immutable JSONB.
        private struct Parent(int head,int end,string path,bool obj)
        {
            internal int Head=head,End=end,Index;
            internal string Path=path;
            internal bool Object=obj;
        }
        private Parent[] _parents=[];
        private int _depth;
        private Entry _row;
        private bool _rootRow;
        private SqlValue _input;
        private string _root="$";
        private bool _eof=true;
        private bool _paths;
        private long _rowid;
        private bool _filterKey;
        private SqlValue _key;
        private bool _filterFullKey;
        private SqlValue _fullKey;
        public override bool Eof=>_eof;
        public override long RowId=>_rowid;
        internal override void FilterValues(int indexNumber,string? indexString,ReadOnlySpan<SqlValue> arguments)
        {
            Reset();_rowid=0;
            int argument=(indexNumber&2)!=0?2:1;
            _filterKey=(indexNumber&4)!=0;if(_filterKey)_key=arguments[argument++].Reencode(TextEncoding.Utf8).OwnedCopy();
            _filterFullKey=(indexNumber&8)!=0;if(_filterFullKey)_fullKey=arguments[argument].Reencode(TextEncoding.Utf8).OwnedCopy();
            _paths=indexString!="";
            if(indexNumber==0 || arguments[0].Type==StorageClass.Null || (indexNumber&2)!=0 && arguments[1].Type==StorageClass.Null)return;
            _input=arguments[0].OwnedCopy();
            // Keep the same UTF-8 root for lookup and the published path. An
            // explicitly UTF-16 argument otherwise converts twice per filter.
            ReadOnlySpan<byte> root=(indexNumber&2)!=0?JsonFunctions.PathBytes(arguments[1]):"$"u8;
            _root=(indexNumber&2)!=0?Encoding.UTF8.GetString(root):"$";
            try{_doc=JsonFunctions.Parse(database,_input);int at=_doc.Lookup(root,out int label);if(at<0)return;
                SqlValue key=SqlValue.Null;string parentPath=_root;
                if(recursive && _root!="$")
                {
                    int split=1;
                    for(int candidate=_root.Length-1;candidate>1;candidate--)
                    {
                        if(_root[candidate] is not ('.' or '['))continue;
                        try{int parent=_doc.Lookup(_root[..candidate],out _);if(parent>=0 && parent+_doc.Header(parent,out _)==(label>0?label:at)){split=candidate;break;}}catch(EngineException){}
                    }
                    if(split>=1){parentPath=_root[..split];string tail=_root[(split+1)..];key=_root[split]=='['?SqlValue.FromInteger(SqliteNumeric.ParseInteger(Encoding.UTF8.GetBytes(tail),out _,out _)):SqlValue.FromText(tail.StartsWith('"') && tail.EndsWith('"')?tail[1..^1]:tail);}
                }
                _row=new Entry(label>0?label:at,at,key,null,_root,recursive?parentPath:_root);
                _rootRow=true;_eof=false;
                if(!recursive && _doc.Type(at) is JsonBinary.Array or JsonBinary.Object)Descend();
                SkipUnmatchedKeys();}
            catch(JsonBinary.ParseError){throw JsonBinary.Malformed();}
        }
        private void Descend()
        {
            int at=_row.Value,start=at+_doc!.Header(at,out int size);
            if(_depth==_parents.Length)System.Array.Resize(ref _parents,Math.Max(4,_depth*2));
            _parents[_depth++]=new(_row.Head,start+size,_row.FullKey,_doc.Type(at)==JsonBinary.Object);
            Advance(start);
        }
        private void Advance(int at)
        {
            while(_depth>0)
            {
                ref var parent=ref _parents[_depth-1];
                if(at<parent.End)
                {
                    if(_depth>1000)throw JsonBinary.TooDeep();
                    var doc=_doc!;int value=at,index=parent.Index++;SqlValue key=SqlValue.Null;string suffix="";
                    // For objects the label precedes the value. Decode it only
                    // if xColumn actually requests KEY, as SQLite does.
                    if(parent.Object)
                    {
                        if(doc.Type(at)<JsonBinary.Text || doc.Type(at)>JsonBinary.TextRaw)throw JsonBinary.Malformed();
                        value=doc.End(at);
                        // json.c/jsonSkipLabel deliberately returns the label
                        // itself when its end reaches the JSONB buffer end.
                        // Keep this permissive traversal separate from Validate:
                        // the same missing-value object remains invalid JSONB.
                        if(value>=doc.Data.Length){value=at;key=doc.Sql(at);}
                        if(_paths){ReadOnlySpan<byte> raw=doc.Payload(at);bool quote=raw.IsEmpty || !char.IsAsciiLetter((char)raw[0]);foreach(byte c in raw)if(!char.IsAsciiLetterOrDigit((char)c))quote=true;
                        suffix=quote?".\""+Encoding.UTF8.GetString(raw)+"\"":"."+Encoding.UTF8.GetString(raw);}
                    }
                    else{key=SqlValue.FromInteger(index);if(_paths)suffix="["+index.ToString(CultureInfo.InvariantCulture)+"]";}
                    _row=new(at,value,key,recursive?parent.Head:null,parent.Path+suffix,parent.Path);_rootRow=false;return;
                }
                if(at!=parent.End)throw JsonBinary.Malformed();
                parent=default;_depth--;
            }
            _eof=true;
        }
        public override SqlValue Column(int ordinal)=>ordinal switch
        {
            0=>!_rootRow && _row.Head!=_row.Value?_doc!.Sql(_row.Head):_row.Key,1=>Value(),2=>TypeValues[_doc!.Type(_row.Value)],3=>_doc!.Type(_row.Value)<JsonBinary.Array?_doc.Sql(_row.Value):SqlValue.Null,
            4=>SqlValue.FromInteger(_row.Head),5=>_row.Parent is int p?SqlValue.FromInteger(p):SqlValue.Null,6=>SqlValue.FromText(_row.FullKey),7=>SqlValue.FromText(_row.Path),8=>JsonBinary.IsBinary(_input)?_input:_input.Cast(Affinity.Text),9=>SqlValue.FromText(_root),_=>SqlValue.Null
        };
        private SqlValue Value()
        {
            var value=_doc!.Sql(_row.Value,binary);
            return binary && _doc.Type(_row.Value)>=JsonBinary.Array?value.WithMetadata(74):value;
        }
        public override void Next()
        {AdvanceRow();SkipUnmatchedKeys();}
        private void SkipUnmatchedKeys()
        {
            // SQLite's VM tests KEY before requesting VALUE. In particular a
            // rejected json_tree root must not render an invalid descendant.
            while(!_eof && (_filterKey && !MatchesKey() || _filterFullKey && !MatchesFullKey()))AdvanceRow();
        }
        private bool MatchesFullKey()
        {
            if(_fullKey.Type!=StorageClass.Text)return false;
            // Keep BINARY equality byte-exact, including invalid UTF-8 and NUL.
            // Decoding the constraint to a string would collapse invalid byte
            // sequences. Only short rejected paths use bounded stack storage;
            // published columns and unusually long paths retain owned values.
            if(_row.FullKey.Length>256)return SqlValue.Compare(Column(6),_fullKey)==0;
            Span<byte> bytes=stackalloc byte[Encoding.UTF8.GetMaxByteCount(_row.FullKey.Length)];
            int length=Encoding.UTF8.GetBytes(_row.FullKey,bytes);
            return bytes[..length].SequenceEqual(_fullKey.Bytes);
        }
        private bool MatchesKey()
        {
            if(_key.Type==StorageClass.Null)return false;
            // jsonEachColumn returns unescaped TEXT labels. Plain JSONB text
            // can be compared in place; escaped labels retain the decoder and
            // its malformed-input behavior. Array keys remain numeric values.
            if(!_rootRow && _row.Head!=_row.Value && _doc!.Type(_row.Head) is JsonBinary.Text or JsonBinary.TextRaw)
                return _key.Type==StorageClass.Text && _doc.Payload(_row.Head).SequenceEqual(_key.Bytes);
            return SqlValue.Compare(Column(0),_key)==0;
        }
        private void AdvanceRow()
        {
            if(_eof)return;_rowid++;
            if(recursive && _doc!.Type(_row.Value) is JsonBinary.Array or JsonBinary.Object)Descend();
            else Advance(_doc!.End(_row.Value));
        }
        internal override void Reset(){System.Array.Clear(_parents,0,_depth);_depth=0;_doc=null;_input=default;_row=default;_root="$";_eof=true;_key=default;_fullKey=default;_filterKey=_filterFullKey=false;}
    }
}
