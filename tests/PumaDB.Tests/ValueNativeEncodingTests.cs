using System.Runtime.InteropServices;
using NUnit.Framework;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class ValueNativeEncodingTests
{
    [TestCase(TextEncoding.Utf16LittleEndian), TestCase(TextEncoding.Utf16BigEndian)]
    public void ShortUtf16AsciiPrefixesAndMalformedTailsMatchNative(TextEncoding encoding)
    {
        using EncodingOracle oracle = new(encoding);
        foreach (int units in new[] { 4, 5, 6, 7 })
        for (int prefix = 0; prefix <= units; prefix++)
        foreach (ushort tail in new ushort[] { 0, 0x7f, 0x80, 0x07ff, 0x0800, 0xd800, 0xdbff, 0xdc00, 0xdfff, 0xffff })
        foreach (bool odd in new[] { false, true })
        {
            byte[] input = new byte[units * 2 + (odd ? 1 : 0)];
            for (int i = 0; i < units; i++)
            {
                ushort value = i < prefix ? (ushort)'a' : tail;
                int low = i * 2 + (encoding == TextEncoding.Utf16LittleEndian ? 0 : 1);
                input[low] = (byte)value; input[low ^ 1] = (byte)(value >> 8);
            }
            if (odd) input[^1] = 0xff;
            Assert.That(SqliteText.Convert(input, encoding, TextEncoding.Utf8),
                Is.EqualTo(oracle.Convert(input, encoding, TextEncoding.Utf8)),
                $"units={units}, prefix={prefix}, tail={tail:X4}, odd={odd}");
        }
    }

    [TestCase(TextEncoding.Utf16LittleEndian), TestCase(TextEncoding.Utf16BigEndian)]
    public void DenseUtf16OutputAndOddTailsStayWithinTheOwnedBuffer(TextEncoding encoding)
    {
        using EncodingOracle oracle = new(encoding);
        // All code units, including surrogate ranges and embedded NUL. Each
        // batch begins with a non-BOM value so binding preserves the bytes.
        for (int first = 0; first < 65536; first += 256)
        {
            byte[] input = new byte[2 + 512 + 1];
            WriteUnit(input, 0, 0x0800);
            for (int i = 0; i < 256; i++) WriteUnit(input, 2 + i * 2, (ushort)(first + i));
            input[^1] = 0xff;
            Assert.That(SqliteText.Convert(input, encoding, TextEncoding.Utf8),
                Is.EqualTo(oracle.Convert(input, encoding, TextEncoding.Utf8)), $"batch {first:X4}");
        }
        // Exercise short and vector-width tails after a maximum-expansion run.
        foreach (int length in new[] { 0, 1, 2, 7, 8, 9, 15, 16, 17, 255, 256, 257 })
        foreach (int ascii in new[] { 0, 1, 7, 8, 9, 17 })
        {
            byte[] input = new byte[(length + ascii) * 2 + 1];
            for (int i = 0; i < length; i++) WriteUnit(input, i * 2, 0x0800);
            for (int i = 0; i < ascii; i++) WriteUnit(input, (length + i) * 2, (ushort)'a');
            Assert.That(SqliteText.Convert(input, encoding, TextEncoding.Utf8),
                Is.EqualTo(oracle.Convert(input, encoding, TextEncoding.Utf8)), $"length {length}, ASCII {ascii}");
        }
        void WriteUnit(byte[] bytes, int offset, ushort unit)
        {
            int low = encoding == TextEncoding.Utf16LittleEndian ? offset : offset + 1;
            bytes[low] = (byte)unit; bytes[low ^ 1] = (byte)(unit >> 8);
        }
    }

    [TestCase(TextEncoding.Utf16LittleEndian), TestCase(TextEncoding.Utf16BigEndian)]
    public void ValidUtf16PrefixesResumeAtTheFirstMalformedUnit(TextEncoding encoding)
    {
        using EncodingOracle oracle = new(encoding);
        ushort[][] malformed = [[0xd800], [0xdc00], [0xd800, 0x41], [0xdc00, 0xd800],
            [0xd800, 0xd800], [0xdfff, 0xdfff], [0xdbff, 0x0800], [0xd800, 0], [0xdc00, 0xffff]];
        // Exercise every position around vector boundaries, following ASCII,
        // two/three-byte characters and valid surrogate pairs. An odd final
        // byte cannot become part of a surrogate pair or leak into the output.
        for (int prefix = 0; prefix <= 65; prefix++)
        foreach (ushort[] suffix in malformed)
        foreach (bool odd in new[] { false, true })
        {
            ushort[] units = [0x0800, ..Enumerable.Repeat((ushort)'a', prefix), 0x00e9,
                0x6f22, 0xd83d, 0xde42, ..suffix];
            byte[] input = new byte[units.Length * 2 + (odd ? 1 : 0)];
            for (int i = 0; i < units.Length; i++)
            {
                int low = i * 2 + (encoding == TextEncoding.Utf16LittleEndian ? 0 : 1);
                input[low] = (byte)units[i]; input[low ^ 1] = (byte)(units[i] >> 8);
            }
            if (odd) input[^1] = 0xff;
            Assert.That(SqliteText.Convert(input, encoding, TextEncoding.Utf8),
                Is.EqualTo(oracle.Convert(input, encoding, TextEncoding.Utf8)),
                $"{encoding}, prefix={prefix}, odd={odd}, suffix={string.Join(',', suffix)}");
        }
    }

    [Test]
    public void AsciiRunBoundariesAndMalformedSuffixesMatchNative()
    {
        foreach (TextEncoding from in Enum.GetValues<TextEncoding>())
        {
            using EncodingOracle oracle = new(from);
            byte[][] suffixes = from == TextEncoding.Utf8
                ? [[], [0], [0x80], [0xc0, 0x80], [0xed, 0xa0, 0x80], [0xf8, 0x80, 0x80, 0x80, 0x80], [0xf0, 0x9f, 0x99, 0x82]]
                : [[], [0, 0], [0, 0xd8], [0xdc, 0], [0, 0xd8, 65, 0], [0, 0xdc, 0, 0xd8]];
            foreach (int prefix in new[] { 0, 1, 7, 8, 9, 15, 16, 17, 31, 32, 33 })
            foreach (int tail in new[] { 0, 1, 7, 8, 17 })
            foreach (byte[] suffix in suffixes)
            {
                byte[] first = SqliteText.Convert(System.Text.Encoding.ASCII.GetBytes(new string('a', prefix)), TextEncoding.Utf8, from);
                byte[] last = SqliteText.Convert(System.Text.Encoding.ASCII.GetBytes(new string('z', tail)), TextEncoding.Utf8, from);
                byte[] input = [..first, ..suffix, ..last];
                foreach (TextEncoding to in Enum.GetValues<TextEncoding>())
                {
                    if (to == from) continue;
                    Assert.That(SqliteText.Convert(input, from, to), Is.EqualTo(oracle.Convert(input, from, to)),
                        $"{from}->{to}, prefix={prefix}, tail={tail}, suffix={Convert.ToHexString(suffix)}");
                }
            }
        }
    }

    [Test]
    public void InvalidUnicodeAndEmbeddedNulsMatchNativeConversionBytes()
    {
        Random random = new(54003);
        List<byte[]> corpus = [[], [0], [0x80], [0xc0, 0x80], [0xe0, 0x82, 0x80], [0xed, 0xa0, 0x80],
            [0xff, 0xbf, 0xbf, 0xbf], [0xf8, 0x80, 0x80, 0x80, 0x80], [0, 0xd8, 0x41, 0],
            [0xdc, 0, 0xd8, 0], [0, 0xd8], [0xfe, 0xff, 0, 65], [0xff, 0xfe, 65, 0]];
        for (int i = 0; i < 300; i++) { byte[] bytes = new byte[random.Next(0, 30)]; random.NextBytes(bytes); corpus.Add(bytes); }
        foreach (TextEncoding from in Enum.GetValues<TextEncoding>())
        {
            using EncodingOracle oracle = new(from);
            foreach (byte[] bytes in corpus)
            foreach (TextEncoding to in Enum.GetValues<TextEncoding>())
            {
                if (from == to) continue;
                // Binding UTF-16 removes a BOM, truncates odd trailing bytes and adopts the database encoding.
                SqlValue bound = SqlValue.FromText(from == TextEncoding.Utf8 ? bytes : bytes.AsSpan(0, bytes.Length & ~1), from).Reencode(from);
                byte[] actual = SqliteText.Convert(bound.Bytes, bound.Encoding, to);
                byte[] expected = oracle.Convert(bytes, from, to);
                Assert.That(actual, Is.EqualTo(expected), $"{from}->{to} {Convert.ToHexString(bytes)}");
            }
        }
    }

    private sealed unsafe class EncodingOracle : IDisposable
    {
        private readonly nint library;
        private readonly nint db;
        private readonly nint statement;
        private readonly delegate* unmanaged<nint, int> finalize;
        private readonly delegate* unmanaged<nint, int> close;
        private readonly delegate* unmanaged<nint, int> reset;
        private readonly delegate* unmanaged<nint, int> step;
        private readonly delegate* unmanaged<nint, int, nint, ulong, nint, byte, int> bind;
        private readonly delegate* unmanaged<nint, int, nint> columnValue;
        private readonly delegate* unmanaged<nint, nint> duplicate;
        private readonly delegate* unmanaged<nint, void> free;
        private readonly delegate* unmanaged<nint, nint> text8;
        private readonly delegate* unmanaged<nint, nint> text16le;
        private readonly delegate* unmanaged<nint, nint> text16be;
        private readonly delegate* unmanaged<nint, int> bytes8;
        private readonly delegate* unmanaged<nint, int> bytes16;

        public EncodingOracle(TextEncoding encoding)
        {
            string? configured = Environment.GetEnvironmentVariable("PUMADB_NATIVE_LIBRARY");
            string? path = configured;
            for (DirectoryInfo? directory = new(AppContext.BaseDirectory); path == null && directory != null; directory = directory.Parent)
            {
                string candidate = Path.Combine(directory.FullName, "artifacts/native/enabled", OperatingSystem.IsWindows() ? "sqlite3.dll" : OperatingSystem.IsLinux() ? "libsqlite3.so" : "libsqlite3.dylib");
                if (File.Exists(candidate)) path = candidate;
            }
            library = NativeLibrary.Load(path ?? throw new FileNotFoundException("Build the pinned native oracle first."));
            var open = (delegate* unmanaged<byte*, nint*, int>)Export("sqlite3_open");
            var prepare = (delegate* unmanaged<nint, byte*, int, nint*, nint, int>)Export("sqlite3_prepare_v2");
            var execute = (delegate* unmanaged<nint, byte*, nint, nint, nint, int>)Export("sqlite3_exec");
            finalize = (delegate* unmanaged<nint, int>)Export("sqlite3_finalize");
            close = (delegate* unmanaged<nint, int>)Export("sqlite3_close");
            reset = (delegate* unmanaged<nint, int>)Export("sqlite3_reset");
            step = (delegate* unmanaged<nint, int>)Export("sqlite3_step");
            bind = (delegate* unmanaged<nint, int, nint, ulong, nint, byte, int>)Export("sqlite3_bind_text64");
            columnValue = (delegate* unmanaged<nint, int, nint>)Export("sqlite3_column_value");
            duplicate = (delegate* unmanaged<nint, nint>)Export("sqlite3_value_dup");
            free = (delegate* unmanaged<nint, void>)Export("sqlite3_value_free");
            text8 = (delegate* unmanaged<nint, nint>)Export("sqlite3_value_text");
            text16le = (delegate* unmanaged<nint, nint>)Export("sqlite3_value_text16le");
            text16be = (delegate* unmanaged<nint, nint>)Export("sqlite3_value_text16be");
            bytes8 = (delegate* unmanaged<nint, int>)Export("sqlite3_value_bytes");
            bytes16 = (delegate* unmanaged<nint, int>)Export("sqlite3_value_bytes16");
            nint database = 0, stmt = 0;
            fixed (byte* filename = ":memory:\0"u8)
                Assert.That(open(filename, &database), Is.Zero);
            db = database;
            string pragma = encoding switch
            {
                TextEncoding.Utf16LittleEndian => "PRAGMA encoding='UTF-16le'\0",
                TextEncoding.Utf16BigEndian => "PRAGMA encoding='UTF-16be'\0",
                _ => "PRAGMA encoding='UTF-8'\0"
            };
            fixed (byte* sql = System.Text.Encoding.UTF8.GetBytes(pragma))
                Assert.That(execute(db, sql, 0, 0, 0), Is.Zero);
            fixed (byte* sql = "SELECT ?1\0"u8)
                Assert.That(prepare(db, sql, -1, &stmt, 0), Is.Zero);
            statement = stmt;
        }

        private nint Export(string name) => NativeLibrary.GetExport(library, name);
        public byte[] Convert(ReadOnlySpan<byte> input, TextEncoding from, TextEncoding to)
        {
            reset(statement);
            byte[] terminated = new byte[input.Length + 2]; input.CopyTo(terminated);
            fixed (byte* data = terminated)
                Assert.That(bind(statement, 1, (nint)data, (ulong)input.Length, -1, (byte)from), Is.Zero);
            Assert.That(step(statement), Is.EqualTo(100));
            nint value = duplicate(columnValue(statement, 0));
            try
            {
                nint pointer = to switch
                {
                    TextEncoding.Utf8 => text8(value),
                    TextEncoding.Utf16LittleEndian => text16le(value),
                    _ => text16be(value)
                };
                int length = to == TextEncoding.Utf8 ? bytes8(value) : bytes16(value);
                return new ReadOnlySpan<byte>((void*)pointer, length).ToArray();
            }
            finally { free(value); }
        }
        public void Dispose() { finalize(statement); close(db); NativeLibrary.Free(library); }
    }
}
