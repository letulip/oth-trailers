using Il2Cpp;
using MelonLoader;
using TestTrailer.Camping;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TestTrailer;

internal static class TrailerCamp
{
    private const float ManualReach=15f, CampReach=20f;
    private sealed class Entry
    {
        public readonly ITrailerTent Tent;
        public readonly TentIntent Intent=new();
        public readonly string Size;
        public int Owner;
        public bool Up, AtCamp;
        public double NextCheck;
        public string Told;
        private Vector3 last;
        private double lastAt;
        private float drawn;
        private bool measured;
        // was: the same trailer's, taken away as it was built anew (a hitching): open as that one stood (spec 48)
        public Entry(Rig rig,Entry was)
        {
            Size=rig.Preset.Name;
            var fold=FoldOut.Make(rig,out var why);
            if(rig.Preset.Name=="S") Tent=new RoofTent(rig,fold);
            else Tent=new PopTop(rig,fold ?? throw new InvalidDataException($"the {rig.Preset.Name}'s roof and awning: {why}"));
            if(was==null) return;
            Intent=was.Intent;
            Up=was.Up;
            Tent.Resume(was.Tent);
        }

        // Over a quarter of a second, not from frame to frame: a guest's copy stands where the network puts its car, and a
        // correction of 3 cm in one frame was a speed that folded it for the whole camp (spec 50)
        public float Speed()
        {
            var p=Tent.Position;
            double now=Time.unscaledTimeAsDouble;
            if (!measured || now-lastAt>=0.25)
            {
                drawn=measured ? Vector3.Distance(last,p)/(float)(now-lastAt) : 0;
                last=p; lastAt=now; measured=true;
            }
            var rig=Tent.Rig;
            float v=drawn;
            if (rig.IsGhost) return v;
            if (rig.Body!=null) v=Math.Max(v,rig.Body.linearVelocity.magnitude);
            if (rig.Hitched && rig.CarBody!=null) v=Math.Max(v,rig.CarBody.linearVelocity.magnitude);
            return v;
        }
    }

    private static readonly Dictionary<Rig,Entry> Entries=new();
    private static readonly HashSet<Rig> Refused=new();
    private static MelonPreferences_Entry<string> keyName;
    private static readonly Keys.Slot Key=new();
    private static double nextScan;
    private static readonly List<(Entry entry,double at)> lately=new();
    internal static bool LocalUp {get; private set;}

    public static void Initialize() =>
        keyName=MelonPreferences.CreateCategory("OverlandTrailerTent").CreateEntry("Key","LeftBracket",
            description:"Fold or unfold your trailer (S: roof tent; M and L: roof, awning; all: kitchen) when nearby and stationary.");

    private static bool Outdoor(out Vector3 fire,out bool cabin)
    {
        fire=default; cabin=false;
        var camp=CampManager.Instance;
        if(camp==null || !camp.IsCamping) return false;
        cabin=camp.IsCampingAtCabin;
        var active=cabin?null:camp.ActiveCampfire;
        if(active==null) return false;
        fire=active.transform.position;
        return true;
    }

    public static void Tick()
    {
        if(keyName==null) return;
        bool pressed=Cars.Any && Keyboard.current!=null && Keys.Driving() && Key.Pressed(Keyboard.current,keyName.Value);
        double now=Time.unscaledTimeAsDouble;
        if(pressed || now>=nextScan)
        {
            nextScan=now+0.25;
            foreach(var (rig,owner) in Trailer.CampRigs())
            {
                if(rig==null || rig.Gone || rig.ModelRenderer==null || Refused.Contains(rig)) continue;
                if(!Entries.TryGetValue(rig,out var e))
                {
                    // told once: a trailer that cannot unfold must not throw at every look
                    var was=lately.Find(l=>l.entry.Owner==owner && l.entry.Size==rig.Preset.Name && now-l.at<1).entry;
                    try { Entries.Add(rig,e=new Entry(rig,was)); }
                    catch(Exception ex)
                    {
                        Refused.Add(rig);
                        MelonLogger.Warning($"Test Trailer: the {rig.Preset.Name} will not unfold ({ex.GetType().Name}: {ex.Message})");
                        continue;
                    }
                }
                e.Owner=owner;
            }
            lately.RemoveAll(l=>now-l.at>=1);
        }
        var mine=Trailer.OwnRig;
        LocalUp=false;
        if(pressed && (mine==null || !Entries.ContainsKey(mine))) Look.Say("No trailer of your own here");
        bool outdoor=Outdoor(out var fire,out bool cabin);
        GroundBeds.Tick(outdoor, fire);
        if(Entries.Count==0) return;
        foreach(var pair in Entries)
        {
            var rig=pair.Key; var e=pair.Value;
            if(rig.Gone || rig.ModelRenderer==null) continue;
            bool local=rig==mine;
            float speed=e.Speed();
            bool nearby=outdoor && NearCamp(rig.Place, fire);
            if(local && outdoor!=e.AtCamp)
            {
                e.AtCamp=outdoor; e.Told=null;
                if(outdoor) MelonLogger.Msg($"Test Trailer: unfolding: camp: your {e.Size}{(rig.IsGhost?" (the host's, drawn here)":"")} {Vector3.Distance(rig.Place,fire):0} m from the fire{(nearby?"":$", more than {CampReach:0}: stays folded")}");
            }
            e.Intent.Camp(local && nearby);
            bool unsafePose=speed>1.5f || e.Tent.Lean>45 || cabin;
            if(unsafePose) e.Intent.Moved();
            bool checkedNow=false;
            if(local && pressed)
            {
                var car=Cars.Mine();
                if(car==null || Vector3.Distance(car.Root.position,e.Tent.Position)>ManualReach)
                    Look.Say("Move within 15 m of your trailer");
                else if(e.Up || e.Intent.Wants) e.Intent.Close();
                else if(cabin || speed>=0.5f) Look.Say("Stop the trailer outdoors to unfold");
                else if(!e.Tent.CanOpen(out var why)) Look.Say(why);
                else {e.Intent.Toggle(); checkedNow=true;}
            }
            bool wants=local?e.Intent.Wants:Coop.TentUp.Contains(e.Owner);
            if(!wants || unsafePose) e.Up=false;
            else if(!e.Up && speed<0.5f && (checkedNow || now>=e.NextCheck))
            {
                e.NextCheck=now+1;
                // another player's: its owner's game has looked for room already, and says it stands open (its drawn place
                // here is a little off the host's); only the legs and the ladder are measured
                string why=null;
                e.Up=checkedNow || e.Tent.CanOpen(out why) || !local;
                if(!e.Up && why!=e.Told) MelonLogger.Msg($"Test Trailer: unfolding: {e.Size} stays folded: {e.Told=why}");
            }
            if(local) LocalUp=e.Up;
            e.Tent.Animate(e.Up);
        }
    }

    // Count each player's trailer once, including a parked trailer or a camper without a roof tent.
    // A car beyond the campsite cannot bring a distant group of trailers into this camp.
    private static bool NearCamp(Vector3 trailer, Vector3 fire)
    {
        if (Vector3.Distance(trailer, fire) <= CampReach) return true;
        foreach (var car in Cars.Every)
        {
            if (!car.Alive) continue;
            var position = car.Root.position;
            if (Vector3.Distance(position, fire) <= CampReach && Vector3.Distance(position, trailer) <= CampReach)
                return true;
        }
        return false;
    }

    internal static void CollectBeds(Vector3 fire, HashSet<int> owners)
    {
        owners.Clear();
        foreach (var (rig, owner) in Trailer.CampRigs())
        {
            if (rig == null || rig.Gone || rig.Root == null || !NearCamp(rig.Place, fire)) continue;
            if (owner >= 0 || rig == Trailer.OwnRig) owners.Add(owner);
        }
    }

    internal static void Remove(Rig rig)
    {
        Refused.Remove(rig);
        if(!Entries.Remove(rig,out var entry)) return;
        entry.Tent.Dispose();
        // built anew this very frame when it was hitched: looked for at once, before it is drawn folded
        lately.Add((entry,Time.unscaledTimeAsDouble));
        nextScan=0;
    }

    public static void Reset()
    {
        foreach(var e in Entries.Values) e.Tent.Dispose();
        Entries.Clear(); Refused.Clear(); lately.Clear(); LocalUp=false;
        CampBeds.Reset();
        GroundBeds.Reset();
        RoofTent.ReleaseAtlas();
    }
}
