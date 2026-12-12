using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;
using UnityEngine.InputSystem;

[assembly: MelonInfo(typeof(TrailerLiveries.Mod), "TrailerLiveries", "0.1.0", "letulip")]
[assembly: MelonGame]
[assembly: MelonAdditionalDependencies("TestTrailer")]

namespace TrailerLiveries;

public sealed class Mod : MelonMod
{
    private TrailerBridge bridge;
    private MelonPreferences_Entry<string> binding;
    private string lastBinding, folder;
    private Key key;
    private object rig;
    private PaintTarget target;
    private readonly Dictionary<string, string> selected = new();
    private double nextPoll, retryAfter;

    public override void OnLateInitializeMelon()
    {
        try
        {
            var assembly = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "TestTrailer");
            bridge = new TrailerBridge(assembly);
            folder = Path.Combine(MelonEnvironment.UserDataDirectory, "TrailerLiveries");
            foreach (string size in new[] { "S", "M", "L" }) Directory.CreateDirectory(Path.Combine(folder, size));
            binding = MelonPreferences.CreateCategory("TrailerLiveries").CreateEntry("CycleKey", "RightBracket",
                description: "Cycle paint on your own hitched or parked trailer while driving.");
            LoggerInstance.Msg($"Cycle with {binding.Value}. Add size-specific PNGs in {folder}.");
        }
        catch (Exception ex)
        {
            bridge = null;
            LoggerInstance.Error($"Could not initialize against TestTrailer 0.0.38: {ex.GetBaseException().Message}");
        }
    }

    private bool Pressed()
    {
        if (binding.Value != lastBinding)
        {
            lastBinding = binding.Value;
            if (!Enum.TryParse(lastBinding?.Trim(), true, out key) || !Enum.IsDefined(typeof(Key), key))
            {
                key = Key.None;
                LoggerInstance.Warning($"Unknown CycleKey '{lastBinding}'. Use an Input System key name such as RightBracket.");
            }
        }
        var kb = Keyboard.current;
        return kb != null && key != Key.None && kb[key].wasPressedThisFrame && bridge.Driving();
    }

    public override void OnUpdate()
    {
        if (bridge == null) return;
        double now = Time.unscaledTimeAsDouble;
        if (now < retryAfter) return;
        try
        {
            bool press = Pressed();
            if (!press && (selected.Count == 0 || now < nextPoll)) return;
            nextPoll = now + 0.5;
            var owned = bridge.OwnedRig();
            if (!ReferenceEquals(owned, rig) || (target != null && !target.Alive))
            {
                target?.Dispose();
                target = null; rig = null;
            }
            if (target == null && owned != null)
            {
                target = bridge.Bind(owned);
                if (target != null)
                {
                    rig = owned;
                    if (selected.TryGetValue(target.Size, out string saved))
                    {
                        var match = Catalog().Find(d => d.Id == saved);
                        if (match == null || !TryApply(match)) selected.Remove(target.Size);
                    }
                }
            }
            if (!press) return;
            if (target == null) { bridge.Say("No trailer of your own here"); return; }
            string current = selected.GetValueOrDefault(target.Size, Design.Sand.Id);
            foreach (var design in Design.After(Catalog(), current))
            {
                if (!TryApply(design)) continue;
                selected[target.Size] = design.Id;
                string message = $"Trailer {target.Size} · {design.Name}";
                bridge.Say(message);
                LoggerInstance.Msg(message);
                break;
            }
        }
        catch (Exception ex)
        {
            retryAfter = now + 5;
            LoggerInstance.Warning($"Livery controls will retry in 5 s: {ex.GetBaseException().Message}");
        }
    }

    private List<Design> Catalog()
    {
        try { return Design.ForSize(Path.Combine(folder, target.Size)); }
        catch (IOException ex) { LoggerInstance.Warning(ex.Message); }
        catch (UnauthorizedAccessException ex) { LoggerInstance.Warning(ex.Message); }
        return Design.ForSize(string.Empty);
    }

    private bool TryApply(Design design)
    {
        try { target.Apply(design); return true; }
        catch (Exception ex)
        {
            LoggerInstance.Warning($"Skipped '{design.Name}' on {target.Size}: {ex.GetBaseException().Message}");
            return false;
        }
    }

    public override void OnDeinitializeMelon() => target?.Dispose();
}
