namespace World.Net;

/// <summary>Validates the LAN address before the client attempts a connection.</summary>
public readonly record struct LanEndpoint(string Host, int Port)
{
    public const int DefaultPort = 7777;

    public static bool TryParse(string input, out LanEndpoint endpoint)
    {
        endpoint = default;
        var text = input.Trim();
        if (text.Length == 0) return false;
        var host = text;
        var port = DefaultPort;
        var colon = text.IndexOf(':');
        if (text[0] == '[')
        {
            var end = text.IndexOf(']');
            if (end < 2) return false;
            host = text[1..end];
            if (Uri.CheckHostName(host) != UriHostNameType.IPv6) return false;
            if (end + 1 < text.Length &&
                (text[end + 1] != ':' || !TryPort(text[(end + 2)..], out port))) return false;
        }
        else if (colon >= 0 && colon == text.LastIndexOf(':'))
        {
            host = text[..colon];
            if (!TryPort(text[(colon + 1)..], out port)) return false;
        }
        if (Uri.CheckHostName(host) == UriHostNameType.Unknown) return false;
        endpoint = new LanEndpoint(host, port);
        return true;
    }

    private static bool TryPort(string text, out int port) =>
        int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out port)
        && port is >= 1 and <= 65535;
}
