using System.Text;

namespace InsuranceClaims.Host.Bootstrap;

/// <summary>The person at the keyboard, as the operator commands see them.</summary>
internal interface IOperatorConsole
{
    /// <summary>False when input or output is redirected; secrets are then neither asked for nor shown.</summary>
    bool IsInteractive { get; }

    void WriteLine(string text);

    string Ask(string prompt);

    /// <summary>Reads without showing what is typed.</summary>
    string AskSecret(string prompt);
}

internal sealed class SystemOperatorConsole : IOperatorConsole
{
    public bool IsInteractive => !Console.IsInputRedirected && !Console.IsOutputRedirected;

    public void WriteLine(string text) => Console.WriteLine(text);

    public string Ask(string prompt)
    {
        Console.Write($"{prompt}: ");
        // Read as UTF-16, so that a name typed in Persian does not arrive as question marks.
        Console.InputEncoding = Encoding.Unicode;
        return Console.ReadLine() ?? string.Empty;
    }

    public string AskSecret(string prompt)
    {
        Console.Write($"{prompt} (hidden): ");
        StringBuilder typed = new();
        while (true)
        {
            ConsoleKeyInfo key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                return typed.ToString();
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (typed.Length > 0)
                {
                    typed.Length--;
                }
            }
            else if (!char.IsControl(key.KeyChar))
            {
                typed.Append(key.KeyChar);
            }
        }
    }
}
