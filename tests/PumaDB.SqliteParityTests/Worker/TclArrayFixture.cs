using System.Globalization;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    // Owned replacements for test1.c's typed arrays. Tokens identify entries
    // in this fixture's dictionary; no address or native allocation is exposed.
    private readonly Dictionary<long, (string Type, SqlValue[] Values)> _fixtureArrays = [];
    private long _nextFixtureArray;

    private void ArrayFixture(JsonElement request, string database)
    {
        if (request.GetProperty("action").GetString() == "install")
        {
            var db = _databases[database];
            db.RegisterModule("carray", new ArrayFixtureModule(this));
            _callbacks[(database, "inttoptr", -1)] = db.RegisterScalar("inttoptr", -1, (context, args) =>
            {
                if (args.Length is not (1 or 2)) throw new InvalidDataException("Array token argument count");
                context.SetResult(checked(args[0].ToInteger() + (args.Length == 2 ? args[1].ToInteger() : 0)));
            });
            _callbacks[(database, "remember", 2)] = db.RegisterScalar("remember", 2, (context, args) =>
            {
                long token = args[1].ToInteger();
                var array = _fixtureArrays[token / 1024];
                int offset = checked((int)(token % 1024));
                if (array.Type != "int64" || offset % 8 != 0 || offset / 8 >= array.Values.Length)
                    throw new InvalidDataException("Remember fixture requires an owned int64 element");
                array.Values[offset / 8] = SqlValue.FromInteger(args[0].ToInteger());
                context.SetResult(args[0]);
            });
            Send(new { kind = "result", code = 0 });
            return;
        }
        string type = request.GetProperty("type").GetString()!;
        string[] inputs = request.GetProperty("values").EnumerateArray().Select(v => v.GetString()!).ToArray();
        if (inputs.Length == 0)
        {
            foreach (long id in _fixtureArrays.Where(p => p.Value.Type == type).Select(p => p.Key).ToArray())
                _fixtureArrays.Remove(id);
            Send(new { kind = "result", code = 0, value = 0 });
            return;
        }
        SqlValue[] values = inputs.Select(value => type switch
        {
            "int32" => SqlValue.FromInteger(int.Parse(value, CultureInfo.InvariantCulture)),
            "int64" => SqlValue.FromInteger(long.Parse(value, CultureInfo.InvariantCulture)),
            "double" => SqlValue.FromReal(double.Parse(value, CultureInfo.InvariantCulture)),
            "char*" => SqlValue.FromText(value),
            _ => throw new InvalidDataException("Unknown owned array type")
        }).ToArray();
        if (values.Length > 128) throw new InvalidDataException("Owned array token stride exceeded");
        long identity = ++_nextFixtureArray;
        _fixtureArrays.Add(identity, (type, values));
        Send(new { kind = "result", code = 0, value = identity * 1024 });
    }

    private sealed class ArrayFixtureModule(TclWorker owner) : VirtualTableModule
    {
        public override bool EponymousOnly => true;
        public override VirtualTable Connect(VirtualTableContext context, IReadOnlyList<string> arguments) => new ArrayFixtureTable(owner);
    }

    private sealed class ArrayFixtureTable(TclWorker owner) : VirtualTable
    {
        public override string Declaration => "CREATE TABLE x(value,pointer HIDDEN,count HIDDEN,ctype HIDDEN)";
        public override void BestIndex(VirtualIndexInfo info)
        {
            int argument = 0;
            for (int column = 1; column <= 3; column++)
            {
                var constraint = info.Constraints.FirstOrDefault(c => c.Usable && c.Column == column && c.Operator == VirtualConstraintOperator.Equal);
                if (constraint is null) break;
                constraint.ArgumentIndex = ++argument;
                constraint.Omit = true;
            }
            info.IndexNumber = argument;
            info.EstimatedRows = 100;
            info.EstimatedCost = argument >= 2 ? 1 : int.MaxValue;
        }
        public override VirtualTableCursor Open() => new ArrayFixtureCursor(owner);
    }

    private sealed class ArrayFixtureCursor(TclWorker owner) : VirtualTableCursor
    {
        private SqlValue[] _values = [];
        private int _position, _offset, _count;
        private string _type = "int32";
        public override bool Eof => _position >= _count;
        public override long RowId => _position + 1;
        public override void Filter(int number, string? text, IReadOnlyList<VirtualTableArgument> arguments)
        {
            _position = _offset = _count = 0;
            if (number < 2 || arguments[0].Value.Type == StorageClass.Null) return;
            _type = number == 3 ? arguments[2].Value.GetText() : "int32";
            if (_type is not ("int32" or "int64" or "double" or "char*"))
                throw new EngineException(ResultCode.Error, "unknown datatype: '" + _type.Replace("'", "''") + "'");
            long token = arguments[0].Value.ToInteger();
            var array = owner._fixtureArrays[token / 1024];
            if (_type != array.Type) throw new InvalidDataException("Owned array type mismatch");
            int width = _type == "int32" ? 4 : 8;
            if (token % 1024 % width != 0) throw new InvalidDataException("Unaligned owned array token");
            _offset = (int)(token % 1024) / width;
            _values = array.Values;
            _count = checked((int)arguments[1].Value.ToInteger());
            if (_count < 0 || _offset + _count > _values.Length) throw new InvalidDataException("Owned array range");
        }
        public override SqlValue Column(int ordinal) => ordinal switch
        {
            0 => _values[_offset + _position],
            1 => SqlValue.Null,
            2 => SqlValue.FromInteger(_count),
            3 => SqlValue.FromText(_type),
            _ => throw new InvalidDataException("Unknown array column")
        };
        public override void Next() => _position++;
    }
}
