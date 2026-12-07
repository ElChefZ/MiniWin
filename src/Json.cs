using System.Text;
using System.Web.Script.Serialization;

namespace MiniWin;

/// <summary>JSON through .NET Framework (no external dependencies).</summary>
public static class Json
{
    public static T? Read<T>(string text) => new JavaScriptSerializer().Deserialize<T>(text);

    public static string Write(object o, bool indent = false)
    {
        string s = new JavaScriptSerializer().Serialize(o);
        return indent ? Pretty(s) : s;
    }

    static string Pretty(string s)
    {
        var sb = new StringBuilder();
        int depth = 0; bool inStr = false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (inStr)
            {
                sb.Append(c);
                if (c == '\\' && i + 1 < s.Length) sb.Append(s[++i]);
                else if (c == '"') inStr = false;
                continue;
            }
            switch (c)
            {
                case '"': inStr = true; sb.Append(c); break;
                case '{':
                case '[':
                    if (i + 1 < s.Length && (s[i + 1] == '}' || s[i + 1] == ']')) { sb.Append(c).Append(s[++i]); break; }
                    sb.Append(c).Append('\n').Append(' ', ++depth * 2); break;
                case '}':
                case ']':
                    sb.Append('\n').Append(' ', --depth * 2).Append(c); break;
                case ',': sb.Append(c).Append('\n').Append(' ', depth * 2); break;
                case ':': sb.Append(": "); break;
                default: sb.Append(c); break;
            }
        }
        return sb.ToString().Replace("\n", "\r\n");
    }
}
