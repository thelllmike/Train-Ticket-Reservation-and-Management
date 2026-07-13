namespace TrainReservation.Client;

/// <summary>Console formatting only — no logic lives here.</summary>
public static class Ui
{
    public static void Banner(string text)
    {
        var line = new string('=', Math.Max(text.Length + 4, 60));
        Write(ConsoleColor.Cyan, line);
        Write(ConsoleColor.Cyan, $"  {text}");
        Write(ConsoleColor.Cyan, line);
    }

    public static void Section(string text)
    {
        Console.WriteLine();
        Write(ConsoleColor.Yellow, $"-- {text} {new string('-', Math.Max(0, 58 - text.Length))}");
    }

    public static void Pass(int step, string label, int status)
        => Write(ConsoleColor.Green, $"  [{step,2}] PASS  {label,-52} {status}");

    public static void Fail(int step, string label, int status, string? error)
    {
        Write(ConsoleColor.Red, $"  [{step,2}] FAIL  {label,-52} {status}");
        if (!string.IsNullOrWhiteSpace(error))
            Write(ConsoleColor.Red, $"            {error}");
    }

    public static void Detail(string text)
    {
        if (!string.IsNullOrWhiteSpace(text))
            Write(ConsoleColor.DarkGray, $"            {text}");
    }

    public static void Info(string text) => Console.WriteLine(text);

    public static void Error(string text) => Write(ConsoleColor.Red, text);

    private static void Write(ConsoleColor colour, string text)
    {
        var previous = Console.ForegroundColor;
        Console.ForegroundColor = colour;
        Console.WriteLine(text);
        Console.ForegroundColor = previous;
    }
}
