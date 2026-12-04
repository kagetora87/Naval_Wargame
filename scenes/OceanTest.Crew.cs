using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Crew;
using NavalWargame.Ships;
using NavalWargame.Testing;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Mg;

namespace NavalWargame.Scenes;

/// <summary>
/// Crew figures and the bow machine guns on the LCS 2. M orders a burst from both machine guns at the nearest
/// intact TEST boat; Shift+M sets off a test blast (light-missile size) on the starboard foredeck edge, by the gun.
/// `-- --capture-crew [tag]` takes the review shots (run with `--fixed-fps 30`); CREW_RUN picks the part:
/// look (default), fire, blast, path (headless numbers), fps. SHOTS limits the shot letters.
/// </summary>
public partial class OceanTest
{
    private ShipCrew _crew;
    private readonly System.Collections.Generic.List<MachineGun> _mgs = new();

    /// <summary>Machine-gun mounts on the LCS 2: each deck edge between the 57 mm gun (Z -30) and the Hellfire
    /// cells (Z -21), 0.75 m inboard of the rail (Takeru, 2026-12-04).</summary>
    private static readonly (float x, float z, float side)[] Lcs2Mgs = { (4.0f, -26f, 1f), (-4.0f, -26f, -1f) };

    private void SetupCrew()
    {
        Ship s = _ships[Lcs2Index];
        if (s.Rig == null) return;
        _crew = new ShipCrew { Ship = s, Ocean = _ocean, World = this, Name = "Lcs2Crew" };
        AddChild(_crew);
        var settings = MachineGunSettings.Load();
        foreach (var (x, z, side) in Lcs2Mgs)
        {
            Vector3 deck = _crew.Deck(new Vector3(x, 7.0f, z));
            var g = new MachineGun
            {
                Ship = s, World = this, Side = side, Settings = settings, Name = $"MG_{(side > 0 ? "S" : "P")}",
                Mount = new Transform3D(Basis.Identity, deck), Targets = () => _testBoats,
            };
            AddChild(g);
            g.Hit += (t, p) => GD.Print($"mg-event HIT {t.Name} at {p}");
            g.BoatDisabled += b => { GD.Print($"mg-event DISABLED {b.Name}"); _boatsHit.Add(b); TestBoat.Disable(b); };
            _mgs.Add(g);
            _crew.ManGun(g);
        }
        _crew.AddStations(ShipCrew.Lcs2Deck);
        if (_gun != null)
            _gun.Fired += (sh, tg) => _crew.MainGunFired(sh.Pos, sh.Vel.Normalized());
        GD.Print($"crew: {_crew.Figures.Count} figures, {_mgs.Count} machine guns on {s.Name}");
    }

    private void FireMgs()
    {
        Ship s = _ships[Lcs2Index];
        Ship tg = _testBoats.Where(b => !_boatsHit.Contains(b)).OrderBy(b => b.GlobalPosition.DistanceTo(s.GlobalPosition)).FirstOrDefault() ?? _testBoats.FirstOrDefault();
        if (tg == null) return;
        foreach (var g in _mgs) g.Engage(tg);
    }

    /// <summary>A test blast on the starboard foredeck edge beside the machine gun (light-missile size).</summary>
    private void TestBlast(float size = 0.3f, float dx = 0.6f, float dz = 3f)
    {
        Ship s = _ships[Lcs2Index];
        var model = (Node3D)s.Rig.Model;
        Vector3 at = model.GlobalTransform * new Vector3(Lcs2Mgs[0].x + dx, 7.6f, Lcs2Mgs[0].z + dz);
        Vector3 dir = (model.GlobalBasis * new Vector3(0f, -1f, 0.15f)).Normalized();     // plunging onto the deck: lands where aimed
        Explosion.At(this, at, dir, s, Weapons.Damage.HoleSpec.LightMissile(), size);
    }

    private string CrewHud() => _mgs.Count == 0 ? "" : $"   M {_mgs[0].Settings.DisplayName}s at TEST boat ({string.Join("/", _mgs.Select(g => g.Manned ? g.Rounds.ToString() : "unmanned"))}), Shift+M test blast";

    // ------------------------------------------------------------------ capture
    private async Task RunCrewCapture()
    {
        string[] args = OS.GetCmdlineUserArgs();
        string tag = args.Length > 1 ? args[^1] : "c1";
        string run = System.Environment.GetEnvironmentVariable("CREW_RUN") ?? "look";
        string only = System.Environment.GetEnvironmentVariable("SHOTS") ?? "";
        bool Want(string k) => only == "" || only.Contains(k);
        Ship s = _ships[Lcs2Index];
        await WaitFrames(20);
        GetTree().ProcessFrame += () => _gameT += (float)GetProcessDeltaTime();
        var model = (Node3D)s.Rig.Model;
        Vector3 f = s.Forward, r = f.Cross(Vector3.Up).Normalized();
        Vector3 L(float x, float y, float z) => model.GlobalTransform * new Vector3(x, y, z);
        MachineGun gS = _mgs[0], gP = _mgs[1];

        if (run == "stride")
        {
            // foot slide while walking: the lower foot's movement over the deck (ship-model space) per frame
            var w = _crew.Figures.First(c => c.Name == "Crew_7");
            w.WalkTo(_crew.Deck(new Vector3(5f, 9f, 52f)));
            float worst = 0f, sum = 0f; int n = 0;
            Vector3 prevL = Vector3.Zero, prevR = Vector3.Zero; bool have = false;
            float t0 = _gameT;
            while (w.Mode == CrewFigure.State.Walk && _gameT < t0 + 15f)
            {
                await WaitFrames(1);
                Vector3 fl = model.ToLocal(w.Sole(-1)), fr = model.ToLocal(w.Sole(1));
                if (have && _gameT > t0 + 0.4f)
                {
                    // both soles sit at the same height (the body vaults over the stance leg), so the planted foot is the
                    // one moving least; the swing foot moves at about twice the walking speed
                    float sL = ((fl - prevL) with { Y = 0 }).Length(), sR = ((fr - prevR) with { Y = 0 }).Length();
                    bool leftDown = sL <= sR;
                    float slide = Mathf.Min(sL, sR);
                    float body = (float)GetProcessDeltaTime() * _crew.Settings.WalkSpeed;
                    worst = Mathf.Max(worst, slide / Mathf.Max(body, 1e-4f)); sum += slide / Mathf.Max(body, 1e-4f); n++;
                    if (n % 6 == 0) GD.Print($"crew-stride t={_gameT - t0:0.00} soleL y={fl.Y:0.000} soleR y={fr.Y:0.000} stance={(leftDown ? "L" : "R")} slide/body={slide / Mathf.Max(body, 1e-4f):0.00}");
                }
                prevL = fl; prevR = fr; have = true;
            }
            GD.Print($"crew-stride planted-foot slide as a share of walking speed: mean {sum / Mathf.Max(n, 1):0.00}, worst {worst:0.00} over {n} frames");
        }
        else if (run == "path")
        {
            // numbers: figures on the deck (heights), gun arcs, a burst at a boat until disabled
            foreach (var c in _crew.Figures) GD.Print($"crew-path {c.Name} local {c.Position} parent {c.GetParent().Name} face {c.FaceIndex} mode {c.Mode}");
            Ship boat = NearBoat(s, 700f);
            GD.Print($"crew-path boat {boat.Name} at {(boat.GlobalPosition - s.GlobalPosition).Length():0} m, MG range {gS.Settings.MaxRange}");
            gS.Settings.MaxRange = 4000f;
            Engine.TimeScale = 2.0;
            int hits = 0, fired = 0;
            foreach (var g in _mgs) { g.Hit += (t, p) => hits++; g.Fired += () => fired++; }
            float t0 = _gameT;
            while (!_boatsHit.Contains(boat) && _gameT < t0 + 50f)
            {
                foreach (var g in _mgs) if (g.Queued == 0) g.Engage(boat);
                await WaitFrames(1);
            }
            GD.Print($"crew-path MG fired {fired} hits {hits} disabled {_boatsHit.Contains(boat)} after {_gameT - t0:0.0} s; trains S {gS.TrainDeg:0} P {gP.TrainDeg:0}");
            Engine.TimeScale = 1.0;
            TestBlast(0.3f, 0.3f, 0.8f);
            await WaitSeconds(4f);
            foreach (var c in _crew.Figures) GD.Print($"crew-path after blast {c.Name} mode {c.Mode} pos {c.GlobalPosition}");
            GD.Print($"crew-path S manned {gS.Manned} P manned {gP.Manned}");
            await WaitSeconds(40f);
            GD.Print($"crew-path after reman S manned {gS.Manned} P manned {gP.Manned}");
        }
        else if (run == "look")
        {
            Vector3 mgS = gS.Model.GlobalPosition, mgP = gP.Model.GlobalPosition;
            // the foredeck from above and astern (same view as the cells picture), close on a gunner, the bridge
            // wing, the flight deck, then RTS heights
            if (Want("a")) await Shot($"{tag}_a_foredeck15", L(0f, 7f, -28f), YawTo(-f * 0.5f + r * 0.85f) , 15f, -38f);
            if (Want("b")) await Track($"{tag}_b_gunner5", () => gS.Model.GlobalPosition + Vector3.Up * 1.1f, YawTo(-f * 0.6f + r * 0.5f), 4.5f, -12f);
            if (Want("c")) await Track($"{tag}_c_gunner_front4", () => gS.Model.GlobalPosition + Vector3.Up * 1.2f, YawTo(f * 0.8f + r * 0.6f), 4f, -8f);
            if (Want("d")) await Track($"{tag}_d_lineup4", () => L(0f, 8f, -49f), YawTo(f * 0.9f + r * 0.3f), 5f, -10f);
            if (Want("e")) await Track($"{tag}_e_bridgewing8", () => L(11.6f, 14f, 7f), YawTo(r * 0.7f - f * 0.5f), 8f, -15f);
            if (Want("f")) await Track($"{tag}_f_flightdeck25", () => L(1f, 9f, 45f), YawTo(-f * 0.6f + r * 0.6f), 25f, -30f);
            if (Want("g")) await Shot($"{tag}_g_rts300", L(0f, 7f, -20f), YawTo(-f * 0.6f - r * 0.7f), 300f, -35f);
            // guns trained out to starboard and port, as when engaging
            gS.Engage(_testBoats[0]); gP.Engage(_testBoats[0]);
            await WaitSeconds(2.5f);
            foreach (var g in _mgs) g.CeaseFire();
            if (Want("h")) await Shot($"{tag}_h_trained15", L(0f, 7f, -26f), YawTo(-f * 0.4f + r * 0.9f), 15f, -30f);
        }
        else if (run == "fire")
        {
            Ship boat = NearBoat(s, 500f);
            gS.Settings.MaxRange = 4000f;
            Vector3 toB = ((boat.GlobalPosition - s.GlobalPosition) with { Y = 0 }).Normalized();
            MachineGun g = _mgs.OrderByDescending(m => r.Dot(toB) * m.Side).First();      // the gun on the boat's side
            int fired = 0; g.Fired += () => fired++;
            float th = -1f; Vector3 hp = Vector3.Zero;
            g.Hit += (t, p) => { th = _gameT; hp = p; };      // latest hit
            g.Engage(boat, 60);
            Vector3 behind = -toB;
            Vector3 sideG = toB.Cross(Vector3.Up).Normalized();
            while (fired < 4) { _rig.SetView(g.Model.GlobalPosition + Vector3.Up * 1.3f, YawTo(behind * 0.5f + sideG * 0.85f), 6f, -10f); await WaitFrames(1); }
            if (Want("a")) Grab(tag, "a_firing6");
            // side-on to the line of fire, gun at the left edge, so the tracers run from the muzzle across the frame
            while (fired < 10) { _rig.SetView(g.Model.GlobalPosition + toB * 22f, YawTo(behind * 0.5f + sideG * 0.85f), 40f, -8f); await WaitFrames(1); }
            for (int i = 0; i < 2; i++) { _rig.SetView(g.Model.GlobalPosition + toB * 22f, YawTo(behind * 0.5f + sideG * 0.85f), 40f, -8f); await WaitFrames(1); }
            if (Want("b")) Grab(tag, "b_tracers40");
            while (fired < 15) { _rig.SetView(s.GlobalPosition + toB * 150f, YawTo(-f * 0.6f - r * 0.7f), 300f, -35f); await WaitFrames(1); }
            if (Want("c")) Grab(tag, "c_rts300");
            // close on the boat: wait for a hit after the move (one may have landed during the RTS shot), then a frame for the strike
            float tc = _gameT; int hold = 0;
            while ((th <= tc || hold < 2) && _gameT < 30f)
            {
                _rig.SetView(boat.GlobalPosition, YawTo(-toB * 0.7f + toB.Cross(Vector3.Up) * 0.7f), 35f, -12f);
                await WaitFrames(1);
                if (th > tc) hold++;
            }
            if (Want("d")) Grab(tag, "d_boat_hits35");
            await WaitSeconds(1.5f);
            if (Want("e")) await NsmShot($"{tag}_e_boat_T1.5", boat.GlobalPosition, YawTo(-toB * 0.7f + toB.Cross(Vector3.Up) * 0.7f), 35f, -12f);
        }
        else if (run == "blast")
        {
            // a light-missile-size blast on the centreline between the machine guns: both gunners are
            // thrown overboard and float; deck hands walk over to the empty guns (splats: CREW_RUN=splat)
            Vector3 mgPos = gS.Model.GlobalPosition;
            float yawV = YawTo(r * 0.8f + f * 0.3f);
            _rig.SetView(mgPos + Vector3.Up * 2f, yawV, 30f, -18f);
            await WaitFrames(4);
            if (Want("a")) Grab(tag, "a_before30");
            TestBlast(0.45f, -4f, 0.6f);      // on the centreline between the guns: both gunners thrown outboard, over the side
            float tb = _gameT;
            await WaitFrames(1); if (Want("b")) Grab(tag, "b_blast30");
            await UntilGame(tb + 0.5f); if (Want("c")) await NsmShot($"{tag}_c_T0.5_thrown30", mgPos + Vector3.Up * 2f, yawV, 30f, -18f);
            await UntilGame(tb + 1.2f); if (Want("d")) await NsmShot($"{tag}_d_T1.2_thrown40", mgPos + Vector3.Up * 1f + r * 6f, yawV, 40f, -15f);
            await UntilGame(tb + 4f);
            var floater = GetTree().Root.FindChildren("Crew_*", "", true, false).OfType<CrewFigure>().FirstOrDefault(c => c.Mode == CrewFigure.State.Floating);
            GD.Print($"crew-blast floater {(floater != null ? floater.Name : "none")}");
            if (Want("e") && floater != null) await NsmShot($"{tag}_e_T4_floating8", floater.GlobalPosition, YawTo(-r * 0.4f + f * 0.6f), 8f, -30f);
            await UntilGame(tb + 6f);
            // the ship has sailed on since the blast: follow the gun mount (mgPos is stale)
            if (Want("f")) await Track($"{tag}_f_T6_after8", () => gS.Model.GlobalPosition + Vector3.Up * 1f, YawTo(-r * 0.5f - f * 0.8f), 8f, -20f);
            if (Want("g")) await Track($"{tag}_g_T6_after_wide20", () => gS.Model.GlobalPosition + Vector3.Up * 1f, YawTo(-r * 0.3f - f * 0.9f), 20f, -45f);
            if (Want("h") || Want("i")) await UntilGame(tb + 30f);
            if (Want("h")) await Track($"{tag}_h_T30_reman12", () => gS.Model.GlobalPosition + Vector3.Up * 1f, YawTo(-r * 0.5f - f * 0.8f), 12f, -25f);
            if (Want("i") && floater != null && IsInstanceValid(floater)) await NsmShot($"{tag}_i_T30_floating_rts300", floater.GlobalPosition, YawTo(-f), 300f, -35f);
        }
        else if (run == "splat")
        {
            // the splat on its own: a flight-deck hand by the hangar face killed by a blast just aft of him (wall splat)
            Vector3 hangarSpot = L(7.5f, 9f, 38f);
            var victim = _crew.Figures.OrderBy(c => (c.GlobalPosition - hangarSpot).Length()).First();
            Vector3 vp = victim.GlobalPosition;
            Vector3 blast = vp + Vector3.Up * 0.8f - f * 0.6f;
            CrewFx.Splat(this, s, vp, blast, _crew.Settings);
            victim.Remove();
            // a second one on the open deck (no bulkhead within 4 m): the deck splat
            var deckHand = _crew.Figures.First(c => c.Name == "Crew_4");
            CrewFx.Splat(this, s, deckHand.GlobalPosition, deckHand.GlobalPosition + Vector3.Up * 2f + f * 0.5f, _crew.Settings);
            deckHand.Remove();
            await Track($"{tag}_a_splat_wall5", () => L(7.5f, 10.5f, 37.5f), YawTo(-f * 0.8f + r * 0.4f), 7f, -12f);
            await Track($"{tag}_b_splat_deck6", () => L(-1.6f, 7f, -50.5f), YawTo(-f * 0.5f + r * 0.5f), 6f, -40f);
        }
        else if (run == "fps")
        {
            async Task Measure(string name, float secs)
            {
                float sum = 0f; int n = 0; float t0 = _gameT;
                while (_gameT < t0 + secs) { await WaitFrames(1); sum += (float)GetProcessDeltaTime(); n++; }
                GD.Print($"crew-fps {name} {sum / Mathf.Max(n, 1) * 1000f:0.00} ms");
            }
            void Show(bool on) { foreach (var c in _crew.Figures) c.Visible = on; foreach (var g in _mgs) g.Model.Visible = on; }
            foreach (var (name, dist, pitch) in new[] { ("close", 40f, -25f), ("rts", 300f, -35f) })
            {
                _rig.SetView(L(0f, 7f, -20f), YawTo(-f * 0.6f - r * 0.7f), dist, pitch);
                await WaitSeconds(1.5f);
                Show(true); await Measure($"{name}-shown", 3f);
                Show(false); await Measure($"{name}-hidden", 3f);
                Show(true); await Measure($"{name}-shown2", 3f);
            }
            gS.Settings.MaxRange = 4000f;
            foreach (var g in _mgs) g.Engage(_testBoats[0], 100);
            await Measure("rts-firing", 5f);
        }
        NavalWargame.World.GameQuit.Request(GetTree());
    }

    /// <summary>A still that follows a moving focus (the ship moves 3 m in the frames a shot waits).</summary>
    private async Task Track(string name, System.Func<Vector3> focus, float yaw, float dist, float pitch)
    {
        for (int i = 0; i < 8; i++) { _rig.SetView(focus(), yaw, dist, pitch); await WaitFrames(1); }
        GetViewport().GetTexture().GetImage().SavePng($"res://captures/{name}.png");
        GD.Print($"captured {name} t={_gameT:0.00}");
    }

    /// <summary>A TEST boat on the LCS 2's starboard beam at about this range, running parallel (crew runs).</summary>
    private Ship NearBoat(Ship s, float range)
    {
        Vector3 r = s.Forward.Cross(Vector3.Up).Normalized();
        Ship b = TestBoat.Spawn(this, s.GlobalPosition + r * range + s.Forward * 100f, s.HeadingDeg + 10f, s.Speed, _ocean, _islands);
        b.Prewarm(10f);
        _wakes.AddShip(b);
        _testBoats.Insert(0, b);
        return b;
    }

    private void Grab(string tag, string name)
    {
        GetViewport().GetTexture().GetImage().SavePng($"res://captures/{tag}_{name}.png");
        GD.Print($"captured {tag}_{name} t={_gameT:0.000}");
    }
}
