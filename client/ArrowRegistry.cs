using System;
using System.Collections.Generic;

namespace Hawks.HighTableBattlePass;

// Registration is idempotent for a whole raid, including after the item is picked up.
internal sealed class ArrowRegistry
{
    readonly HashSet<string> seen = new(StringComparer.Ordinal);

    internal static bool Recoverable(string key) =>
        key is "arrow" or "arrow3" or "arrow4" or "arrow5";

    internal void Clear() => seen.Clear();

    internal bool Register(string id, string key, Func<bool> register)
    {
        if (!Recoverable(key) || id?.Length != 24)
            return false;
        foreach (char c in id)
            if (!Uri.IsHexDigit(c))
                return false;
        if (!seen.Add(id))
            return true;
        bool ok = false;
        try
        {
            return ok = register();
        }
        finally
        {
            if (!ok)
                seen.Remove(id);
        }
    }
}
