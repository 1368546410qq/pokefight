using PokeFight.Tools;

if (args.Length == 0 || args.Contains("--help"))
{
    Console.WriteLine("dotnet run --project tools/move-import -- FILE_OR_DIR [--data data] [--design] [--merge] [--apply]");
    return args.Length == 0 ? 2 : 0;
}

try
{
    var options = args.Skip(1).ToList();
    bool apply = options.Remove("--apply"), merge = options.Remove("--merge"), design = options.Remove("--design");
    string data = "data";
    if (options.IndexOf("--data") is int index and >= 0 && index + 1 < options.Count)
    {
        data = options[index + 1];
        options.RemoveRange(index, 2);
    }
    if (options.Count > 0) throw new ArgumentException("Unknown or incomplete option: " + options[0]);
    MoveBatch.Run(args[0], data, apply, merge, design, Console.Out);
    return 0;
}
catch (Exception e)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}
