using System;
using System.IO;
using System.Linq;
using System.Reflection;
using ProbablyStolenMixer;

class Program
{
    static void VerifyComponentAmounts()
    {
        int cases = 0;
        // With largest-remainder allocation the rare part can lose a microliter as volume rises.
        var alabama = new[] { 5, 3, 1 };
        if (WaterHelper.SplitProportionally(alabama, 4)[2] != 1 || WaterHelper.SplitProportionally(alabama, 5)[2] != 0)
            throw new Exception("Native non-monotone fixture changed");
        foreach (var source in new[] { new[] { 0, 7 }, new[] { 1, 1, 1 }, alabama, new[] { 1, 29, 30, 0 } })
        {
            int total = source.Sum();
            var native = Enumerable.Range(0, total + 1).Select(v => WaterHelper.SplitProportionally(source, v)).ToArray();
            for (int s = 0; s < source.Length; s++)
            foreach (int step in new[] { 1, 2, 5, 10, 50, 1000 })
            for (int capacity = 0; capacity <= total + 1; capacity++)
            {
                int limit = Math.Min(capacity, total);
                var reachable = new bool[source[s] + 2];
                for (int v = step; v <= limit; v += step) reachable[native[v][s]] = true;
                const int current = 3;
                for (int delta = -1; delta < reachable.Length; delta++)
                {
                    string error = ComponentAmountPlanner.Plan(current, current + delta, capacity, total, source[s], step,
                        v => WaterHelper.SplitProportionally(source, v)[s], out int volume);
                    bool ok = delta <= 0 || reachable[delta];
                    if ((error == null) != ok || ((!ok || delta <= 0) && volume != 0))
                        throw new Exception($"Native reachability: [{string.Join(",", source)}] idx={s} step={step} cap={capacity} delta={delta} volume={volume} error={error}");
                    if (ok && delta > 0 && (volume <= 0 || volume > limit || volume % step != 0 || native[volume][s] != delta || native[volume].Sum() != volume || native[volume].Where((part, i) => part < 0 || part > source[i]).Any()))
                        throw new Exception("Native component dose inexact or not conserved");
                    cases++;
                }
            }
        }
        var stock = new[] { 25000, 75000 };
        int Selected(int v) => WaterHelper.SplitProportionally(stock, v)[0];
        if (ComponentAmountPlanner.Plan(2000, 5000, 12000, 100000, 25000, 1000, Selected, out int add) != null || add != 12000)
            throw new Exception("2 mL to 5 mL from 25% source must pour 12 mL");
        if (ComponentAmountPlanner.Plan(2000, 5000, 12000, 100000, 25000, 5000, Selected, out add) != "amount_step_limit" || add != 0)
            throw new Exception("Off-grid component dose must not move liquid");
        int probes = 0;
        var trace = new[] { 1, int.MaxValue - 1 };
        int Trace(int v) { probes++; return WaterHelper.SplitProportionally(trace, v)[0]; }
        if (ComponentAmountPlanner.Plan(0, 1, 1234567, int.MaxValue, 1, 1, Trace, out add) != "amount_search_limit" || add != 0 || probes > 256)
            throw new Exception("Large dilute searches must be bounded");
        if (ComponentAmountPlanner.Plan(0, int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue, 1, v => v, out add) != null || add != int.MaxValue)
            throw new Exception("Large component targets must not overflow");
        Console.WriteLine($"Component amounts: {cases} native grid/capacity/goal cases plus mixed stock and int limits passed.");
    }

    static int Main(string[] args)
    {
        var assembly = typeof(WaterHelper).Assembly;
        foreach (var type in assembly.GetTypes())
        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            if (field.Name == "VERSION_NUMBER" || field.Name == "TEXT_VERSION")
                Console.WriteLine("Game version " + type.Name + "." + field.Name + "=" + (field.IsLiteral ? field.GetRawConstantValue() : field.GetValue(null)));
        using (var metadata = DseCecil.AssemblyDefinition.ReadAssembly(assembly.Location))
        foreach (var type in metadata.MainModule.Types)
        foreach (var field in type.Fields)
            if (field.Name == "VERSION_NUMBER") Console.WriteLine("Version metadata " + type.FullName + "=" + field.Constant);
        int checks = 0;
        var random = new Random(12345);
        for (int trial = 0; trial < 10000; trial++)
        {
            var source = Enumerable.Range(0, 12).Select(_ => random.Next(0, 100000)).ToArray();
            int sourceTotal = source.Sum();
            int total = random.Next(10000, 1000000);
            int selected = random.Next(source.Length);
            int targetAmount = random.Next(0, total);
            int added = random.Next(1, sourceTotal + 1);
            double desired = (targetAmount + (double)source[selected] / sourceTotal * added) / (total + added) * 100;
            var plan = MixPlanner.Plan(total, targetAmount, total + sourceTotal, sourceTotal, source[selected], desired);
            if (!plan.Success) throw new Exception("Reachable plan failed: " + plan.Reason);
            if (plan.IsNoOp) continue;
            int[] moved = WaterHelper.SplitProportionally(source, plan.TransferMicroliters);
            if (moved.Sum() != plan.TransferMicroliters) throw new Exception("Volume not conserved");
            for (int i = 0; i < source.Length; i++)
                if (moved[i] < 0 || moved[i] > source[i]) throw new Exception("Component not conserved");
            double fraction = ((long)targetAmount + moved[selected]) / (double)(total + (long)plan.TransferMicroliters);
            if (Math.Abs(fraction - desired / 100) > MixPlanner.FractionTolerance)
                throw new Exception("Actual game rounding exceeded tolerance");
            double previousError = Math.Abs((double)targetAmount / total - desired / 100);
            for (int level = 0; level <= 4; level++)
            {
                var metered = MeteredMixPlanner.Plan(total, targetAmount, total + sourceTotal,
                    sourceTotal, source[selected], desired, level,
                    amount => WaterHelper.SplitProportionally(source, amount)[selected]);
                if (!metered.Success)
                {
                    if (metered.Failure != MixFailure.PrecisionLimit) throw new Exception("Unexpected metering failure");
                    continue;
                }
                int amount = metered.TransferMicroliters;
                if (amount % MeteredMixPlanner.ResolutionMicroliters(level) != 0 || amount > sourceTotal)
                    throw new Exception("Metered dose not on resolution grid");
                int[] transfer = WaterHelper.SplitProportionally(source, amount);
                if (transfer.Sum() != amount) throw new Exception("Metered volume not conserved");
                double actualFraction = ((long)targetAmount + transfer[selected]) / (double)((long)total + amount);
                double error = Math.Abs(actualFraction - desired / 100);
                if (error > previousError + 1e-12) throw new Exception($"Upgrade reduced accuracy trial={trial} level={level} previous={previousError:R} actual={error:R} total={total} component={targetAmount} source={sourceTotal}/{source[selected]} desired={desired:R}");
                if (Math.Abs(actualFraction - metered.PredictedFraction) > 1e-12) throw new Exception("Metered prediction mismatch");
                previousError = error;
            }
            checks++;
        }
        Console.WriteLine("Actual WaterHelper.SplitProportionally: " + checks + " transfer cases and all five metering levels passed.");
        var tiny = WaterHelper.SplitProportionally(new[] { 2, 3 }, 3);
        if (tiny[0] != 1 || tiny[1] != 2 || tiny[0] / 4.0 != 0.25) throw new Exception("Tiny-volume rounding regression");
        Console.WriteLine("Tiny-volume rounding regression passed: 1uL + 3uL yields exactly 25%.");
        VerifyComponentAmounts();
        string managed = Path.GetDirectoryName(assembly.Location)!;
        string game = "/data/SteamLibrary/steamapps/common/Probably Stolen/Probably Stolen_Data/Managed";
        var allowed = System.IO.Directory.GetFiles(game, "*.dll").Select(Path.GetFileNameWithoutExtension).ToArray();
        string folder = Path.GetFullPath("dist/PrecisionMixer");
        string[] spriteStates = { "precision_mixer", "precision_mixer_target", "precision_mixer_source", "precision_mixer_both" };
        foreach (int state in new[] { 0, 1, 3, 2, 0, 2, 3, 1, 0 })
        {
            string key = MixerSprite.Key((state & 1) != 0, (state & 2) != 0);
            if (key != spriteStates[state] || !File.Exists(Path.Combine(folder, "Textures", "Items", key + ".png")))
                throw new Exception("Missing or incorrect container-state sprite: " + key);
        }
        Console.WriteLine("Sprite states passed: all four variants exist; insertion/removal sequences select the correct art.");
        var manifest = ModLoader.ParseManifestForTools(folder, out string problem);
        if (manifest == null || problem != null) throw new Exception("Manifest invalid: " + problem);
        Console.WriteLine("Game manifest parser passed: " + manifest.ID + " / " + manifest.ModVersion);
        if (args.Length != 1) throw new ArgumentException("Pass the game's PlayerSettings.bundleVersion as the only argument.");
        var normalizeVersion = typeof(ModUIManager).GetMethod("NormalizeVersion", BindingFlags.NonPublic | BindingFlags.Static)!;
        string Normalize(string value) => (string)normalizeVersion.Invoke(null, new object[] { value })!;
        string actual = Normalize(args[0]);
        bool Matches(string declared)
        {
            string version = Normalize(declared);
            return version.Length > 0 && actual.Length > 0 &&
                (version == actual || version.StartsWith(actual + ".") || actual.StartsWith(version + "."));
        }
        if (Matches("VERSION 100-Rev6")) throw new Exception("Display-version regression check failed");
        if (!manifest.GameVersions.Any(Matches)) throw new Exception("Manifest does not match Application.version " + args[0]);
        Console.WriteLine("Compatibility passed using game NormalizeVersion: " + string.Join(",", manifest.GameVersions) + " matches " + args[0]);
        using (var mod = DseCecil.AssemblyDefinition.ReadAssembly(Path.Combine(folder, "ProbablyStolenMixer.dll")))
        {
            var machine = mod.MainModule.Types.Single(t => t.Name == "MixerMachine");
            if (machine.Fields.Count(f => f.FieldType.Name == "GameSlotInventory") != 2)
                throw new Exception("Mixer must have exactly two bottle slots and no battery slot");
            if (machine.Fields.Count(f => f.FieldType.Name == "GameGridInventory") != 1)
                throw new Exception("Mixer must have one chemical module grid");
            var references = mod.MainModule.GetMemberReferences().OfType<DseCecil.MethodReference>().ToArray();
            if (!references.Any(m => m.DeclaringType.Name == "MachineBlender" && m.Name == "SetupChemModuleGrid"))
                throw new Exception("Missing native chemical module installation/locking setup");
            if (references.Any(m => m.DeclaringType.Name == "PowerHelper" || m.Name == "SetupBatterySlot" || m.Name == "PowerPanel"))
                throw new Exception("Battery or power dependency remains in the mod");
            int shapeBindings = machine.Methods.Where(m => m.HasBody).Sum(m => m.Body.Instructions
                .Select(i => i.Operand).OfType<DseCecil.MethodReference>()
                .Count(call => call.Name == "SetSpriteAndShapeFromMod"));
            if (shapeBindings != 2)
                throw new Exception("Expected sprite-derived shape at creation and once again after saved shape restoration");
            Console.WriteLine("Footprint migration bindings passed: creation and loaded callback both rebuild the sprite-derived shape.");
            string source = File.ReadAllText(Path.Combine("src", "MixerMachine.cs"));
            if (source.Contains("mayInventoryAddItemFunc +="))
                throw new Exception("Module acceptance must not OR-combine the cap predicate");
            foreach (var method in new[] { "TryManualPlan", "ManualBottleInfo" }.Select(name => machine.Methods.Single(m => m.Name == name)))
            {
                var calls = method.Body.Instructions.Select(i => i.Operand).OfType<DseCecil.MethodReference>();
                if (calls.Any(m => m.DeclaringType.Name == "Liquid" || m.DeclaringType.Name == "L10n" && m.Name == "LiquidName"
                    || m.DeclaringType.Name == "MeteredMixPlanner" || m.Name == "GetLiquidParts"))
                    throw new Exception("Manual mode must not inspect chemical composition");
            }
            if (!mod.MainModule.Types.Any(t => t.Name == "MixerPurchasePatch") || !mod.MainModule.Types.Any(t => t.Name == "MixerBulkPurchasePatch"))
                throw new Exception("Direct and bulk purchase tracking patches are required");
            Console.WriteLine("Manual-mode isolation checks passed: manual planning has no chemical analysis calls; direct/bulk purchase hooks present.");
        }
        var scan = ModScanner.Scan(new[] { Path.Combine(folder, "ProbablyStolenMixer.dll") }, allowed, folder, false);
        Console.WriteLine("Scanner: " + scan.MethodsScanned + " methods; capabilities=" + string.Join(",", scan.Capabilities));
        Console.WriteLine(scan.FormatFindings(100));
        if (scan.Error != null) Console.WriteLine(scan.Error);
        if (scan.Refused || scan.Capabilities.Count != 0) return 1;
        Console.WriteLine("Game scanner passed with no capabilities or hard flags.");
        return 0;
    }
}
