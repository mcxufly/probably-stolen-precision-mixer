// Copyright (C) 2026 XuFly
// SPDX-License-Identifier: GPL-3.0-only
// See LICENSE and NOTICE for license terms and warranty disclaimer.

#nullable enable
using System;
using System.Globalization;

namespace ProbablyStolenMixer
{
    // Integers here are thousandths of one percentage point: 12.555% is 12555.
    internal static class TargetPercent
    {
        internal static int Step(int modules) => modules >= 4 ? 1 : modules >= 2 ? 10 : 100;
        internal static int Clamp(int value) => Math.Max(0, Math.Min(100000, value));
        internal static int FromLegacyTenths(int value) => Math.Max(0, Math.Min(1000, value)) * 100;
        internal static string Format(int value) => (value / 1000m).ToString("0.0##", CultureInfo.InvariantCulture);

        // A null error means the value can be applied without rounding.
        internal static string? Parse(string input, int modules, out int value)
        {
            value = 0;
            string text = input.Trim();
            if (text.EndsWith("%", StringComparison.Ordinal) || text.EndsWith("％", StringComparison.Ordinal))
                text = text.Substring(0, text.Length - 1).TrimEnd();
            if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out decimal parsed) || parsed < 0 || parsed > 100)
                return "input_invalid";
            int point = text.IndexOf('.');
            int step = Step(modules);
            int digits = step == 1 ? 3 : step == 10 ? 2 : 1;
            if (point >= 0 && text.TrimEnd('0').Length - point - 1 > digits)
                return "input_precision";
            value = (int)(parsed * 1000m);
            return null;
        }
    }
}
