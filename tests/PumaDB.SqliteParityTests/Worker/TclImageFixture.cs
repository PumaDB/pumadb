using System.Text.Json;
using PumaDB.Api;
using PumaDB.Platform;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private readonly Dictionary<Database,MemoryVfs> _corruptImages=[];
    private uint _ftsPendingByte=PumaDB.Core.DatabaseConstants.PendingByte;
    private bool _skipExtraSchemaChecks;

    // Native deserialize installs bytes before reading the schema. The public
    // managed Deserialize API deliberately validates a complete image first.
    // Corruption schedules need the former setup boundary, so install their
    // exact image in an owned VFS and let the original SQL read the damage.
    // Only the rollback-to-WAL header conversion used by Deserialize changes.
    private Database OpenFtsCorruptImage(byte[] bytes,DatabaseOptions options,bool readOnly,int maximum)
    {
        if(bytes.Length>maximum || bytes.Length<100)throw new InvalidDataException("Invalid FTS image fixture size");
        var memory=MemoryVfs.CreateEphemeral(maximum);const string path="/fts-corrupt-image.db";
        try
        {
            using(var file=memory.Open(path))
            {
                file.Write(0,bytes);
                file.Write(18,[2,2]);file.Sync();
            }
            var copy=Database.Open(path,options with{Vfs=memory,Storage=options.Storage with{
                ReadOnly=readOnly,CheckpointOnClose=false,TestPendingByte=_ftsPendingByte}});
            copy.TestSkipExtraSchemaChecks=_skipExtraSchemaChecks;
            _corruptImages.Add(copy,memory);return copy;
        }
        catch{memory.ReleasePrivateStorage();throw;}
    }

    private void ImageOperation(string name, JsonElement request)
    {
        string schema = request.GetProperty("schema").GetString()!;
        if (request.GetProperty("method").GetString() == "serialize")
        {
            Send(new { kind = "result", code = 0, hex = Convert.ToHexString(_databases[name].Serialize(schema)) });
            return;
        }

        byte[] bytes = Convert.FromHexString(request.GetProperty("hex").GetString()!);
        bool readOnly=request.GetProperty("readOnly").GetBoolean();int maximum=request.GetProperty("maximumBytes").GetInt32();
        bool corrupt=request.TryGetProperty("corruptFixture",out var fixture) && fixture.GetBoolean();
        if(corrupt && schema!="main")throw new InvalidDataException("FTS corrupt-image fixture requires its own main image");
        var copy = corrupt?OpenFtsCorruptImage(bytes,_databases[name].Options,readOnly,maximum):
            Database.Deserialize(bytes, _databases[name].Options,readOnly,maximum);
        if(request.TryGetProperty("sharedFts4Image",out var shared) && shared.GetBoolean())
        {
            if(!corrupt)throw new InvalidDataException("Shared FTS reader requires the owned corrupt-image lane");
            copy.RegisterModule("fts3",new SharedFtsImageModule());
            copy.TestFtsConfiguration=true;
        }
        if (schema == "main")
        {
            // The reviewed idle-owner fixtures replace their own connection.
            // Database.Deserialize never mutates another connection's identity.
            Close(name);
            _databases.Add(name, copy);
            InstallProgress(copy);
            InstallFtsCorruptionPrng(copy);
        }
        else
        {
            using (copy) copy.BackupTo(_databases[name], destinationSchema: schema);
        }
        Send(new { kind = "result", code = 0 });
    }

    // The original malformed images predate FTS4. Route only their existing
    // schema declarations to the retained shared posting reader; no bytes are
    // repaired and no FTS3 module is registered by the library itself.
    private sealed class SharedFtsImageModule:VirtualTableModule
    {
        public override VirtualTable Create(VirtualTableContext context,IReadOnlyList<string> arguments)
            =>throw new InvalidOperationException("Only existing FTS3 image declarations belong to this fixture");
        public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)
        {
            // fts3InitMethod only recognizes tokenize= in an FTS3 declaration.
            // Text such as content='' is an ordinary column named content;
            // interpreting it as an FTS4 option changes the original image.
            List<string> shared=[];bool tokenizer=false;
            foreach(string raw in arguments)
            {
                var tokens=PumaDB.Sql.SqlTokenizer.Tokenize(raw);
                if(!tokenizer && raw.StartsWith("tokenize",StringComparison.OrdinalIgnoreCase) &&
                    raw.Length>8 && !char.IsLetterOrDigit(raw[8]) && raw[8]!='_')
                {shared.Add(raw);tokenizer=true;}
                else if(tokens.Count>0)shared.Add("\""+PumaDB.Sql.SqlText.UnquoteIdentifier(tokens[0].Text).Replace("\"","\"\"")+"\"");
            }
            shared.Add("matchinfo=fts3");
            return new PumaDB.Extensions.FtsTable(context,shared,false,false){TestLegacyImage4=true};
        }
        public override bool IsShadowName(string suffix)=>suffix is "content" or "segments" or "segdir" or "stat";
    }
}
