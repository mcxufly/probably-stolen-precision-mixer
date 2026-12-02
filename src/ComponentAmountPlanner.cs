// SPDX-License-Identifier: GPL-3.0-only
#nullable enable
using System;

namespace ProbablyStolenMixer
{
    internal static class ComponentAmountPlanner
    {
        // The native splitter allocates arrays on the Unity thread.
        private const int MaxProbes = 256;

        internal static string? Plan(int current, int goal, int capacityLeft, int sourceTotal,
            int sourceSelected, int step, Func<int, int> splitSelected, out int volume)
        {
            volume = 0;
            if (current < 0 || goal < 0 || capacityLeft < 0 || sourceTotal < 0 ||
                sourceSelected < 0 || sourceSelected > sourceTotal || step <= 0 || splitSelected == null)
                return "invalid_bottle";
            if (current >= goal) return null;
            int need = goal - current;
            if (sourceSelected == 0) return "amount_no_component";
            if (sourceSelected < need) return "insufficient_source";

            // Native splits give either floor or ceiling of the exact component quota.
            // Outside the open interval (need - 1, need + 1) no split can work.
            long ideal = (long)need * sourceTotal, stride = (long)step * sourceSelected;
            long lower = ideal - sourceTotal;
            if ((long)capacityLeft * sourceSelected <= lower) return "insufficient_capacity";
            long first = lower / stride + 1;
            long last = Math.Min((ideal + sourceTotal - 1) / stride, Math.Min(capacityLeft, sourceTotal) / step);
            if (first > last) return "amount_step_limit";

            // Start near the ideal (or capacity edge). Largest-remainder allocation is
            // not monotone: a smaller volume can contain MORE of the selected component.
            long left = Math.Min(ideal / stride, last), right = left + 1;
            for (int probes = 0; left >= first || right <= last; probes++)
            {
                if (probes == MaxProbes) return "amount_search_limit";
                long index = right > last || (left >= first && ideal - left * stride <= right * stride - ideal)
                    ? left-- : right++;
                int candidate = (int)(index * step);
                if (splitSelected(candidate) == need) { volume = candidate; return null; }
            }
            return step == 1 && capacityLeft < sourceTotal ? "insufficient_capacity" : "amount_step_limit";
        }
    }
}
