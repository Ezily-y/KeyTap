using System;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO;
using System.Linq;
using System.Text;
using KeyInput;

partial class KeyTap
{
    sealed class Slot
    {
        public int Key, X, Y, W, H;
        public string Title;
    }

    static readonly Slot[] layout = ReadKeyboard();
    static Slot[] ReadKeyboard()
    {
        using (var reader = new StreamReader(typeof(KeyTap).Assembly.GetManifestResourceStream("Keyboard.txt")))
        {
            return reader.ReadToEnd().Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(line =>
            {
                var a = line.Trim().Split(' ');
                return new Slot
                {
                    Key = int.Parse(a[0]),
                    Title = a[1],
                    X = int.Parse(a[2]),
                    Y = int.Parse(a[3]),
                    W = int.Parse(a[4]),
                    H = int.Parse(a[5])
                };
            }).ToArray();
        }
    }

    static bool CanRepeat(int k)
    {
        switch (k)
        {
            case 13:
            case 269:
            case 27:
            case 191:
            case 91:
            case 92:
            case 93:
            case 144:
            case 145:
            case 20:
            case 44:
            case 19:
                return false;
            default:
                return !Repeat.Protected(k);
        }
    }

    static IEnumerable<int> ReadExtended(string text)
    {
        foreach (var token in text.Split(','))
        {
            int k;
            if (int.TryParse(token, out k) && CanRepeat(k) && layout.Any(slot => slot.Key == k))
                yield return k;
        }
    }
}
