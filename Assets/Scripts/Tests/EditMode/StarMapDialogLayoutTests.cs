using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace GoF2Remake.Tests
{
    public sealed class StarMapDialogLayoutTests
    {
        [Test]
        public void StarMapChoiceDialogUsesAFluidButtonColumn()
        {
            string source = File.ReadAllText(Path.Combine(Application.dataPath, "UI/StarMap/StarMap.uss"));
            string buttons = Block(source, ".map-dialog--choice .map-dialog-buttons");
            string choice = Block(source, ".map-dialog--choice .map-dialog-button");
            StringAssert.Contains("align-items: stretch", buttons);
            StringAssert.Contains("width: 100%", choice);
            StringAssert.Contains("min-width: 0", choice);
        }

        static string Block(string source, string selector)
        {
            // The selector itself, not a longer one it begins (".map-dialog-button" in ".map-dialog-buttons").
            int start = -1;
            for (int at = source.IndexOf(selector, System.StringComparison.Ordinal); at >= 0; at = source.IndexOf(selector, at + 1, System.StringComparison.Ordinal))
            {
                int after = at + selector.Length;
                if (after < source.Length && (char.IsWhiteSpace(source[after]) || source[after] == '{')) { start = at; break; }
            }
            Assert.GreaterOrEqual(start, 0, selector);
            int open = source.IndexOf('{', start), close = source.IndexOf('}', open);
            Assert.Greater(close, open, selector);
            return source.Substring(open, close - open);
        }
    }
}
