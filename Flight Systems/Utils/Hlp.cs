using System;
using VRage.Game.ModAPI.Ingame;

namespace IngameScript
{
    // Short wrappers for calls that repeat dozens of times. Every call costs fewer characters after minify.
    static class Hlp
    {
        public const StringComparison OC = StringComparison.OrdinalIgnoreCase;

        public static bool E(string s) => string.IsNullOrEmpty(s);

        public static bool W(string s) => string.IsNullOrWhiteSpace(s);

        // null or closed block
        public static bool D(IMyEntity e) => e == null || e.Closed;

        // Case-insensitive tag check (block names and Custom Data). Read-only: never rewrites text.
        public static bool Has(string s, string t) => s != null && !string.IsNullOrEmpty(t) && s.IndexOf(t, OC) >= 0;
    }
}
