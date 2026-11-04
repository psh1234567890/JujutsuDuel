using System;
using System.Globalization;

namespace JujutsuDuel.Diagnostics
{
    // Pure argument validation shared by Editor tests and opt-in development QA.
    // It does not change the window or silently accept whatever size rendered.
    public static class GameplayQaResolution
    {
        public static bool TryParse(string[] arguments, out int width, out int height, out string error)
        {
            width = 1920;
            height = 1080;
            error = null;
            bool foundWidth = false, foundHeight = false;
            if (arguments == null)
            {
                error = "Arguments are missing.";
                return false;
            }
            for (int i = 0; i < arguments.Length; i++)
            {
                bool isWidth = string.Equals(arguments[i], "-screen-width", StringComparison.OrdinalIgnoreCase);
                bool isHeight = string.Equals(arguments[i], "-screen-height", StringComparison.OrdinalIgnoreCase);
                if (!isWidth && !isHeight) continue;
                if ((isWidth && foundWidth) || (isHeight && foundHeight))
                {
                    error = "Duplicate window dimension argument.";
                    return false;
                }
                if (++i >= arguments.Length || !int.TryParse(arguments[i], NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out int value) || value < 64 || value > 8192)
                {
                    error = "Window dimensions must be integers in64..8192.";
                    return false;
                }
                if (isWidth) { width = value; foundWidth = true; }
                else { height = value; foundHeight = true; }
            }
            if (foundWidth != foundHeight)
            {
                error = "Specify both -screen-width and -screen-height, or neither for1920x1080.";
                return false;
            }
            return true;
        }
    }
}
