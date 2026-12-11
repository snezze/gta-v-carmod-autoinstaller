namespace Installer;

public static class Ui
{
    private static void Tag(string tag, ConsoleColor color, string text)
    {
        Console.ForegroundColor = color;
        Console.Write(tag);
        Console.ResetColor();
        Console.WriteLine(" " + text);
    }

    public static void Title(string text)
    {
        Console.WriteLine();
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("== " + text + " ==");
        Console.ResetColor();
    }

    public static void Ok(string text) => Tag("[ OK ]", ConsoleColor.Green, text);
    public static void Missing(string text) => Tag("[MISS]", ConsoleColor.Red, text);
    public static void Warn(string text) => Tag("[WARN]", ConsoleColor.Yellow, text);
    public static void Err(string text) => Tag("[FAIL]", ConsoleColor.Red, text);
    public static void Info(string text) => Tag("[info]", ConsoleColor.Gray, text);
    public static void Step(string text) => Tag("[ -- ]", ConsoleColor.DarkCyan, text);
    public static void Line(string text) => Console.WriteLine("       " + text);
    public static void Blank() => Console.WriteLine();

    public static bool Confirm(string question, bool defaultValue = true)
    {
        Console.Write(question + (defaultValue ? " [Y/n]: " : " [y/N]: "));
        var key = Console.ReadLine();
        if (string.IsNullOrWhiteSpace(key)) return defaultValue;
        return key.Trim().ToLowerInvariant() is "y" or "yes";
    }

    public static string Ask(string question)
    {
        Console.Write(question + ": ");
        return (Console.ReadLine() ?? "").Trim().Trim('"');
    }

    public static string Human(long bytes)
    {
        string[] u = { "B", "KB", "MB", "GB" };
        double v = bytes;
        int i = 0;
        while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
        return $"{v:0.#} {u[i]}";
    }
}
