using System.Reflection;

namespace PumaDB.Samples;

internal sealed class SampleDirectory : IDisposable
{
    private readonly bool temporary;
    private readonly string marker;
    public string Folder { get; }
    public string Command { get; }
    public Durability Durability { get; }

    public string DatabasePath => Path.Combine(Folder, "main.db");

    public DatabaseOptions Options => new()
    {
        ForeignKeys = true,
        Storage = new() { Durability = Durability }
    };

    public Database Open(bool readOnly = false, string? path = null) => Database.Open(
        path ?? DatabasePath,
        Options with
        {
            Storage = Options.Storage with
            {
                ReadOnly = readOnly,
                Create = !readOnly
            }
        });

    private SampleDirectory(string? folder, string command, bool reset, Durability durability)
    {
        string name = Assembly.GetEntryAssembly()!.GetName().Name!;
        temporary = folder is null;
        Folder = folder is null
            ? Path.Combine(Path.GetTempPath(), "pumadb-sample-" + Guid.NewGuid().ToString("N"))
            : Path.GetFullPath(folder);
        Command = command;
        Durability = durability;
        marker = Path.Combine(Folder, ".pumadb-sample");

        // A persistent directory belongs to one sample; never reset an unrelated database.
        if (Directory.Exists(Folder))
        {
            if ((File.GetAttributes(Folder) & FileAttributes.ReparsePoint) != 0)
            {
                throw new ArgumentException("A sample directory cannot be a symbolic link.");
            }

            if (Directory.EnumerateFileSystemEntries(Folder).Any(entry =>
                (File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0))
            {
                throw new ArgumentException("Symbolic links are not allowed in a sample data directory.");
            }

            if (Directory.EnumerateFileSystemEntries(Folder).Any() &&
                (!File.Exists(marker) || File.ReadAllText(marker) != name))
            {
                throw new ArgumentException("The directory is not owned by this sample. Choose an empty directory.");
            }
        }

        Directory.CreateDirectory(Folder);
        File.WriteAllText(marker, name);

        // Reset only known database files and WAL sidecars, preserving other files in the directory.
        if (reset)
        {
            foreach (string database in new[] { "main.db", "import.db", "backup.db" })
            {
                foreach (string suffix in new[] { "", "-wal", "-shm" })
                {
                    File.Delete(Path.Combine(Folder, database + suffix));
                }
            }
        }
    }

    public static int Run(string[] args, Action<SampleDirectory> action, params string[] commands)
    {
        try
        {
            string? folder = null;
            string command = "demo";
            bool reset = false;
            Durability durability = Durability.Full;
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--help":
                        Console.WriteLine(
                            "Usage: [demo" + string.Concat(commands.Select(c => "|" + c)) +
                            """
                            ] [--data-dir DIRECTORY] [--reset] [--durability normal|full]
                            No arguments: bounded demo in a temporary directory, WAL/FULL.
                            """);
                        return 0;
                    case "--data-dir" when i + 1 < args.Length &&
                        !args[i + 1].StartsWith("--", StringComparison.Ordinal):
                        folder = args[++i];
                        break;
                    case "--durability" when i + 1 < args.Length:
                        durability = args[++i] switch
                        {
                            "normal" => Durability.Normal,
                            "full" => Durability.Full,
                            _ => throw new ArgumentException("Durability must be normal or full.")
                        };
                        break;
                    case "--reset":
                        reset = true;
                        break;
                    case "demo":
                        command = "demo";
                        break;
                    default:
                        if (!commands.Contains(args[i], StringComparer.Ordinal))
                        {
                            throw new ArgumentException("Unknown or incomplete argument: " + args[i]);
                        }

                        command = args[i];
                        break;
                }
            }

            using var directory = new SampleDirectory(folder, command, reset, durability);
            action(directory);
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.GetType().Name + ": " + error.Message);
            return 1;
        }
    }

    public void Dispose()
    {
        if (temporary && File.Exists(marker))
        {
            Directory.Delete(Folder, recursive: true);
        }
    }
}
