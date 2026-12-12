using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;
using UnityEngine.InputSystem;
using TestTrailer;

namespace TrailerLiveries;

internal sealed class Finishes : IDisposable
{
    private bool ready;
    private MelonPreferences_Entry<string> binding;
    private string lastBinding, folder;
    private Key key;
    private Rig rig;
    private PaintTarget target;
    private readonly Dictionary<string, string> selected = new();
    private readonly HashSet<string> unsaved = new();
    private string applied = Design.Sand.Id;
    private double retryAfter, nextSave;
    // What the room is told (Coop): this player's liveries, so the others draw them on its trailer
    internal static string Chosen { get; private set; } = "";
    // The other players' trailers here, in the liveries their owners told (spec 50)
    private sealed class Other { public PaintTarget Target; public string Worn; }
    private readonly Dictionary<Rig, Other> others = new();
    private double othersAfter;

    public void Initialize()
    {
        try
        {
            folder = Path.Combine(MelonEnvironment.UserDataDirectory, "TrailerLiveries");
            foreach (string size in new[] { "S", "M", "L" })
            {
                Directory.CreateDirectory(Path.Combine(folder, size));
                var path = SelectionPath(size);
                try
                {
                    if (File.Exists(path)) selected[size] = File.ReadAllText(path);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    MelonLogger.Warning($"Could not read the saved {size} livery: {ex.Message}");
                }
            }
            binding = MelonPreferences.CreateCategory("TrailerLiveries").CreateEntry("CycleKey", "RightBracket",
                description: "Cycle paint on your own hitched or parked trailer while driving.");
            Chosen = PaintNames.Write(selected);
            ready = true;
            MelonLogger.Msg($"Cycle with {binding.Value}. Add size-specific PNGs in {folder}.");
        }
        catch (Exception ex)
        {
            ready = false;
            MelonLogger.Error($"Could not initialize trailer liveries: {ex.GetBaseException().Message}");
        }
    }

    private string SelectionPath(string size) => Path.Combine(folder, size, "selected.txt");

    private void Save(string size)
    {
        var path = SelectionPath(size);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            try
            {
                File.WriteAllText(temp, selected[size]);
                File.Move(temp, path, overwrite: true);
            }
            finally { File.Delete(temp); }
            unsaved.Remove(size);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (unsaved.Add(size)) MelonLogger.Warning($"Could not save the {size} livery; will retry: {ex.Message}");
            nextSave = Time.unscaledTimeAsDouble + 5;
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
                MelonLogger.Warning($"Unknown CycleKey '{lastBinding}'. Use an Input System key name such as RightBracket.");
            }
        }
        var kb = Keyboard.current;
        return kb != null && key != Key.None && kb[key].wasPressedThisFrame && Keys.Driving();
    }

    public void Update()
    {
        if (!ready) return;
        double now = Time.unscaledTimeAsDouble;
        if (unsaved.Count > 0 && now >= nextSave)
            foreach (var size in unsaved.ToArray()) Save(size);
        UpdateOthers(now);
        if (now < retryAfter) return;
        try
        {
            // A trailer is built anew, in its own sand, at every hitching: the livery chosen goes on it once, in the frame it
            // was built in, before it is drawn. Nothing is read again till then: one reference compared a frame.
            bool press = Pressed();
            var owned = Trailer.OwnRig;
            if (!press && (selected.Count == 0 || (ReferenceEquals(owned, rig) && (target == null || target.Alive)))) return;
            if (!ReferenceEquals(owned, rig) || (target != null && !target.Alive))
            {
                target?.Dispose();
                target = null; rig = null;
            }
            if (target == null && owned != null)
            {
                var model = owned.Preset.Model;
                if (owned.ModelRenderer != null && model != null)
                    target = new PaintTarget(owned.Preset.Name, owned.ModelRenderer, model.Parts, model.Uvs);
                if (target != null)
                {
                    rig = owned;
                    applied = Design.Sand.Id;
                    if (selected.TryGetValue(target.Size, out string saved) && saved != applied)
                    {
                        var match = Catalog(target.Size).Find(d => d.Id == saved);
                        if (match != null && TryApply(match)) applied = match.Id;
                    }
                }
            }
            if (!press) return;
            if (target == null) { Look.Say("No trailer of your own here"); return; }
            foreach (var design in Design.After(Catalog(target.Size), applied))
            {
                if (!TryApply(design)) continue;
                applied = selected[target.Size] = design.Id;
                Chosen = PaintNames.Write(selected);
                Save(target.Size);
                string message = $"Trailer {target.Size} · {design.Name}";
                Look.Say(message);
                MelonLogger.Msg(message);
                break;
            }
        }
        catch (Exception ex)
        {
            retryAfter = now + 5;
            MelonLogger.Warning($"Livery controls will retry in 5 s: {ex.GetBaseException().Message}");
        }
    }

    private void UpdateOthers(double now)
    {
        if (now < othersAfter || (Coop.Seat == Seat.Single && others.Count == 0)) return;
        try
        {
            foreach (var gone in others.Where(o => o.Key.Gone || (o.Value.Target != null && !o.Value.Target.Alive)).ToArray())
            {
                others.Remove(gone.Key);
                gone.Value.Target?.Dispose();
            }
            if (Coop.Seat == Seat.Single) return;
            foreach (var (rig, owner) in Trailer.CampRigs())
            {
                if (owner < 0 || owner == Coop.Me || rig == null || rig.Gone || rig.ModelRenderer == null || rig == Trailer.OwnRig) continue;
                string size = rig.Preset.Name, wanted = Coop.PaintOf(owner, size);
                if (wanted == null) continue;
                if (!others.TryGetValue(rig, out var other)) others.Add(rig, other = new Other());
                if (other.Worn == wanted) continue;
                // tried once, whatever comes of it
                other.Worn = wanted;
                var design = Catalog(size).Find(d => d.Id == wanted);
                if (design == null)
                    MelonLogger.Msg($"Test Trailer: liveries: player {owner}'s trailer {size} wears '{wanted}', which is not in this game: factory sand here");
                other.Target ??= new PaintTarget(size, rig.ModelRenderer, rig.Preset.Model.Parts, rig.Preset.Model.Uvs);
                other.Target.Apply(design ?? Design.Sand);
                if (design != null)
                    MelonLogger.Msg($"Test Trailer: liveries: player {owner}'s trailer {size} in '{design.Name}', as that player's game told");
            }
        }
        catch (Exception ex)
        {
            othersAfter = now + 5;
            MelonLogger.Warning($"Test Trailer: liveries: another player's trailer not painted: {ex.GetBaseException().Message}");
        }
    }

    private List<Design> Catalog(string size)
    {
        try { return Design.ForSize(Path.Combine(folder, size)); }
        catch (IOException ex) { MelonLogger.Warning(ex.Message); }
        catch (UnauthorizedAccessException ex) { MelonLogger.Warning(ex.Message); }
        return Design.ForSize(string.Empty);
    }

    private bool TryApply(Design design)
    {
        try { target.Apply(design); return true; }
        catch (Exception ex)
        {
            MelonLogger.Warning($"Skipped '{design.Name}' on {target.Size}: {ex.GetBaseException().Message}");
            return false;
        }
    }

    public void Dispose()
    {
        foreach (var size in unsaved.ToArray()) Save(size);
        target?.Dispose();
        foreach (var other in others.Values) other.Target?.Dispose();
    }
}
