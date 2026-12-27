// Finds IMEIs and Apple or Samsung serial numbers in free text. The same extraction runs on
// receipt notes and on spreadsheet cells, so formatting differences don't matter.
// C# 5 syntax so it builds with the in-box csc.exe.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SoldDeviceMarker
{
    public enum IdKind
    {
        Imei,
        Serial,
        // Letters only, so it could be an ordinary word. Only matched against
        // IMEI/serial columns and never reported as missing.
        WeakSerial
    }

    public class Identifier
    {
        public string Value;
        public IdKind Kind;
    }

    public static class Identifiers
    {
        // Not the decimals of a number: Excel can store 990 as 989.999999999999998.
        private static readonly Regex PlainImei = new Regex(@"(?<![0-9]|[0-9]\.)[0-9]{15}(?![0-9])");
        // e.g. "35 678901 234567 8". The lookahead lets candidates overlap.
        private static readonly Regex SpacedImei = new Regex(@"(?<![0-9])(?=([0-9](?:[ \-/.]?[0-9]){14})(?![0-9]))");
        // Not Samsung model codes such as SM-X110NZAAEUB, which are on the box next to the serial.
        private static readonly Regex Token = new Regex(@"(?<![A-Z0-9]|SM-)[A-Z0-9]{10,13}(?![A-Z0-9])");
        private static readonly Regex ProductWord = new Regex(@"^S?(IPHONE|IPAD|IPOD|IMAC|MACBOOK|AIRPOD|GALAXY|SAMSUNG|WATCH)");

        public static List<Identifier> Find(string text)
        {
            var found = new List<Identifier>();
            if (string.IsNullOrEmpty(text)) return found;
            var seen = new HashSet<string>();
            text = text.ToUpperInvariant().Replace('\u00A0', ' ');

            foreach (Match m in PlainImei.Matches(text))
                Add(found, seen, m.Value, IdKind.Imei);

            foreach (Match m in SpacedImei.Matches(text))
            {
                string digits = Regex.Replace(m.Groups[1].Value, "[^0-9]", "");
                if (PassesLuhn(digits)) Add(found, seen, digits, IdKind.Imei);
            }

            foreach (Match m in Token.Matches(text))
            {
                AddSerial(found, seen, m.Value);
                // Apple barcodes scan with an extra leading "S".
                if (m.Value[0] == 'S' && m.Value.Length >= 11) AddSerial(found, seen, m.Value.Substring(1));
            }
            return found;
        }

        private static void AddSerial(List<Identifier> found, HashSet<string> seen, string s)
        {
            if (s.Length < 10 || s.Length > 12 || ProductWord.IsMatch(s)) return;
            bool letter = Regex.IsMatch(s, "[A-Z]"), digit = Regex.IsMatch(s, "[0-9]");
            if (!letter) return; // phone numbers, barcodes
            Add(found, seen, s, digit ? IdKind.Serial : IdKind.WeakSerial);
        }

        private static void Add(List<Identifier> found, HashSet<string> seen, string value, IdKind kind)
        {
            if (seen.Add(value)) found.Add(new Identifier { Value = value, Kind = kind });
        }

        public static bool PassesLuhn(string digits)
        {
            int sum = 0;
            for (int i = 0; i < digits.Length; i++)
            {
                int d = digits[digits.Length - 1 - i] - '0';
                if (i % 2 == 1) { d *= 2; if (d > 9) d -= 9; }
                sum += d;
            }
            return sum % 10 == 0;
        }
    }
}
