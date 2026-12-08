using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Sensors.Link;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Vehicles;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Decoys;
using NavalWargame.Weapons.Ew;
using NavalWargame.Weapons.Sm6;

namespace NavalWargame.Sensors.Emcon;

/// <summary>RF band classification for emitters registered in <see cref="EmitterRegistry"/>.</summary>
public enum EmitterBand
{
    SearchRadar,
    FireControlRadar,
    Jammer,
    ActiveSeeker,
    Datalink,
}

/// <summary>
/// Immutable snapshot of one active RF radiator for ESM/RWR queries.
/// <see cref="SectorCenterDeg"/> and <see cref="SectorHalfWidthDeg"/> define the radiating azimuth arc
/// (true degrees, 0 = North clockwise; 180 = omnidirectional 360°).
/// </summary>
public readonly record struct ActiveEmitter(
    Node3D Owner,
    int Side,
    Vector3 Position,
    float AntennaHeightM,
    EmitterBand Band,
    float PowerKw,
    float GainDb,
    string EmitterId,
    float SectorCenterDeg,
    float SectorHalfWidthDeg)
{
    /// <summary>True when this emitter radiates toward <paramref name="worldPos"/> in horizontal azimuth.</summary>
    public bool RadiatesToward(Vector3 worldPos)
    {
        if (SectorHalfWidthDeg <= 0f) return false;
        if (SectorHalfWidthDeg >= 180f) return true;
        float bearing = EmconRules.BearingDeg(Position, worldPos);
        return EmconRules.IsBearingInSector(bearing, SectorCenterDeg, SectorHalfWidthDeg);
    }
}

/// <summary>
/// Unified zero-allocation snapshot registry of every currently radiating RF emitter across ships,
/// aircraft, helicopters, jammers, active missile seekers, and Link 16 datalinks.
/// Silenced or battle-damaged emitters are omitted.
/// </summary>
public static class EmitterRegistry
{
    private static readonly List<ActiveEmitter> _snapshot = new();
    private static ulong _cachedFrame = ulong.MaxValue;
    private static bool _dirty = true;

    /// <summary>Marks the cached frame snapshot stale so the next <see cref="Active"/> call rebuilds it.</summary>
    public static void Invalidate() => _dirty = true;

    /// <summary>Clears cached emitters (used when resetting test worlds).</summary>
    public static void Clear()
    {
        _snapshot.Clear();
        _cachedFrame = ulong.MaxValue;
        _dirty = true;
    }

    /// <summary>Returns the current frame's active RF emitters, rebuilding at most once per frame (or on invalidation).</summary>
    public static IReadOnlyList<ActiveEmitter> Active()
    {
        ulong frame = Engine.GetProcessFrames();
        if (_dirty || frame != _cachedFrame)
        {
            Rebuild();
            _cachedFrame = frame;
            _dirty = false;
        }
        return _snapshot;
    }

    /// <summary>Forces an immediate snapshot rebuild on the current frame and returns it.</summary>
    public static IReadOnlyList<ActiveEmitter> Refresh()
    {
        _dirty = true;
        return Active();
    }

    private static void Rebuild()
    {
        _snapshot.Clear();
        var emconRules = EmconRules.Load();
        var radarRules = RadarRules.Load();

        if (radarRules.Enabled)
        {
            // 1. Shipboard search / nav / fire-control radars
            var shipRadars = ShipRadar.All;
            for (int i = 0; i < shipRadars.Count; i++)
            {
                var sr = shipRadars[i];
                if (!GodotObject.IsInstanceValid(sr) || sr.Ship == null || !GodotObject.IsInstanceValid(sr.Ship) || sr.Ship.Sunk) continue;
                if (!sr.IsInsideTree() || !sr.Ship.IsInsideTree()) continue;
                if (sr.Ship is Submarine ownSub && ownSub.CurrentDepthMeters > 19f) continue;

                var emcon = EmconController.Resolve(sr.Ship);
                GetRadarArc(emcon, out float secCenter, out float secHalf);
                if (secHalf <= 0f) continue;

                int mountCount = sr.AntennaCount;
                for (int mIdx = 0; mIdx < mountCount; mIdx++)
                {
                    var m = sr.AntennaMount(mIdx);
                    if (!sr.Working(m)) continue;
                    var set = m.Set;
                    if (set == null) continue;
                    string id = !string.IsNullOrEmpty(set.ShortName) ? set.ShortName : set.DisplayName;
                    EmitterBand band = EmconRules.IsFireControlRadar(set) ? EmitterBand.FireControlRadar : EmitterBand.SearchRadar;
                    _snapshot.Add(new ActiveEmitter(
                        sr.Ship,
                        sr.Ship.Side,
                        sr.Ship.GlobalPosition with { Y = m.Height },
                        Mathf.Max(m.Height, 1f),
                        band,
                        set.Power,
                        set.AntennaGain,
                        id,
                        secCenter,
                        secHalf));
                }
            }

            // 1b. Active SARH terminal fire-control illuminators (SPG-62 / Mk 95 / Type 054B X-Band ICWI)
            foreach (var ch in FireControlChannels.AllTracked)
            {
                if (ch.Ship == null || !GodotObject.IsInstanceValid(ch.Ship) || ch.Ship.Sunk || !ch.Ship.IsInsideTree()) continue;
                var allocs = ch.ActiveAllocations;
                for (int ai = 0; ai < allocs.Count; ai++)
                {
                    var al = allocs[ai];
                    if (!al.UsesIlluminator || al.IlluminatedTargetPos is not Vector3 tp) continue;
                    float bearing = EmconRules.BearingDeg(ch.Ship.GlobalPosition, tp);
                    _snapshot.Add(new ActiveEmitter(
                        ch.Ship,
                        ch.Ship.Side,
                        ch.Ship.GlobalPosition,
                        22f,
                        EmitterBand.FireControlRadar,
                        12f,
                        36f,
                        ch.IlluminatorEmitterId,
                        bearing,
                        12f));
                }
            }

            // 2. Airborne MH-60R APS-153 radars
            var helos = Helicopter.All;
            for (int i = 0; i < helos.Count; i++)
            {
                var h = helos[i];
                if (!GodotObject.IsInstanceValid(h) || !h.IsInsideTree() || !h.RadarWorking) continue;
                AddAirborneRadar(h, h.Side, h.GlobalPosition, Mathf.Max(h.GlobalPosition.Y, 1f), h.RadarSet);
            }

            // 3. Airborne fixed-wing P-8A APY-10 radars
            var aircraft = Aircraft.Aircraft.All;
            for (int i = 0; i < aircraft.Count; i++)
            {
                var ac = aircraft[i];
                if (!GodotObject.IsInstanceValid(ac) || !ac.IsInsideTree() || !ac.RadarWorking) continue;
                AddAirborneRadar(ac, ac.Side, ac.GlobalPosition, Mathf.Max(ac.GlobalPosition.Y, 20f), ac.RadarSet);
            }

            // 3b. Fixed coastal surveillance radars (high-elevation shore sites)
            var fixedRadars = World.Theater.FixedRadarSite.All;
            for (int i = 0; i < fixedRadars.Count; i++)
            {
                var fr = fixedRadars[i];
                if (fr == null || !GodotObject.IsInstanceValid(fr) || !fr.IsInsideTree() || !fr.IsOperational) continue;
                if (fr.Side < 0) continue;
                var emcon = EmconController.Resolve(fr);
                if (emcon != null && emcon.EffectiveState is EmconState.Alpha or EmconState.Bravo) continue;
                _snapshot.Add(new ActiveEmitter(
                    fr,
                    fr.Side,
                    new Vector3(fr.Site.Pos.X, fr.AntennaElevationM, fr.Site.Pos.Y),
                    Mathf.Max(fr.AntennaElevationM, 10f),
                    EmitterBand.SearchRadar,
                    100f * Mathf.Max(Vehicles.Eabo.EaboRules.Load().FixedRadarPowerMultiplier, 1f),
                    30f,
                    $"{fr.Site.Name} OTH",
                    0f,
                    180f));
            }

            // 3c. Mobile EABO AN/TPS-80 G/ATOR surveillance radars
            var gators = GatorVehicle.All;
            for (int i = 0; i < gators.Count; i++)
            {
                var g = gators[i];
                if (g == null || !GodotObject.IsInstanceValid(g) || !g.IsInsideTree() || !g.RadarWorking) continue;
                var set = g.RadarSet;
                if (set == null) continue;
                var emcon = EmconController.Resolve(g);
                GetRadarArc(emcon, out float secCenter, out float secHalf);
                if (secHalf <= 0f) continue;
                string id = !string.IsNullOrEmpty(set.ShortName) ? set.ShortName : set.DisplayName;
                _snapshot.Add(new ActiveEmitter(
                    g,
                    g.Side,
                    g.AntennaWorldPosition,
                    Mathf.Max(g.AntennaElevationM, 4f),
                    EmconRules.IsFireControlRadar(set) ? EmitterBand.FireControlRadar : EmitterBand.SearchRadar,
                    set.Power,
                    set.AntennaGain,
                    id,
                    secCenter,
                    secHalf));
            }
        }

        // 4. Electronic warfare jammers
        var jammers = Jammer.All;
        for (int i = 0; i < jammers.Count; i++)
        {
            var j = jammers[i];
            if (!GodotObject.IsInstanceValid(j) || !j.IsInsideTree() || !j.Working) continue;
            var js = j.Settings;
            Node3D owner = (Node3D)j.Ship ?? (j.GetParent() as Node3D) ?? j;
            int side = j.Ship != null ? j.Ship.Side
                : owner is Helicopter h ? h.Side
                : owner is Aircraft.Aircraft ac ? ac.Side
                : -1;
            float height = j.Ship != null ? Mathf.Max(j.GlobalPosition.Y, 18f) : Mathf.Max(j.GlobalPosition.Y, 1f);
            string id = !string.IsNullOrEmpty(js.DisplayName) ? js.DisplayName : "Jammer";
            _snapshot.Add(new ActiveEmitter(
                owner,
                side,
                j.GlobalPosition,
                height,
                EmitterBand.Jammer,
                emconRules.DefaultJammerPowerKw * Mathf.Max(js.Strength, 0.1f),
                emconRules.DefaultJammerGainDb,
                id,
                0f,
                180f));
        }

        // 4b. Hovering Mk 234 Nulka active RF repeater decoys
        var nulkas = Weapons.Nulka.NulkaDecoy.All;
        for (int i = 0; i < nulkas.Count; i++)
        {
            var nd = nulkas[i];
            if (nd == null || !GodotObject.IsInstanceValid(nd) || !nd.IsInsideTree() || !nd.Radiating) continue;
            _snapshot.Add(new ActiveEmitter(
                nd,
                nd.Side,
                nd.GlobalPosition,
                Mathf.Max(nd.GlobalPosition.Y, 15f),
                EmitterBand.Jammer,
                nd.Settings?.RepeaterPowerKw ?? 40f,
                18f,
                "nulka_rf",
                0f,
                180f));
        }

        // 4c. Airborne directional Standoff EW Escort pods (EA-18G / J-16D)
        var ewPods = Aircraft.Bvr.StandoffEwPod.All;
        for (int i = 0; i < ewPods.Count; i++)
        {
            var pod = ewPods[i];
            if (pod == null || !GodotObject.IsInstanceValid(pod) || !pod.Working) continue;
            Node3D owner = (Node3D)pod.HostAircraft ?? (pod.GetParent() as Node3D) ?? pod;
            _snapshot.Add(new ActiveEmitter(
                owner,
                pod.Side,
                pod.GlobalPosition,
                Mathf.Max(pod.GlobalPosition.Y, 20f),
                EmitterBand.Jammer,
                pod.EmitterPowerKw,
                pod.EmitterGainDb,
                "standoff_ew_pod",
                pod.AimAzimuthDeg,
                Mathf.Clamp(pod.BeamHalfWidthDeg, 1f, 180f)));
        }

        // 5. Active missile radar seekers (Harpoon, SM-6 terminal ARH)
        var threats = ThreatPicture.InFlight;
        for (int i = 0; i < threats.Count; i++)
        {
            if (threats[i] is not Missile m || !GodotObject.IsInstanceValid(m) || !m.IsInsideTree() || !m.EmittingRadar) continue;
            Vector3 nose = m.Velocity.LengthSquared() > 1f ? m.Velocity.Normalized() : -m.GlobalBasis.Z;
            float heading = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(nose.X, -nose.Z)), 360f);
            string id = m.Settings != null && !string.IsNullOrEmpty(m.Settings.DisplayName) ? m.Settings.DisplayName : "ActiveSeeker";
            _snapshot.Add(new ActiveEmitter(
                m,
                m.LaunchSide,
                m.GlobalPosition,
                Mathf.Max(m.GlobalPosition.Y, 2f),
                EmitterBand.ActiveSeeker,
                emconRules.DefaultSeekerPowerKw,
                emconRules.DefaultSeekerGainDb,
                id,
                heading,
                Mathf.Clamp(m.SeekerConeWidth * 0.5f, 1f, 180f)));
        }

        var sm6s = Sm6Missile.All;
        for (int i = 0; i < sm6s.Count; i++)
        {
            var sm6 = sm6s[i];
            if (!GodotObject.IsInstanceValid(sm6) || !sm6.IsInsideTree() || !sm6.ActiveSeekerOn || sm6.Outcome != null) continue;
            Vector3 nose = sm6.Velocity.LengthSquared() > 1f ? sm6.Velocity.Normalized() : -sm6.GlobalBasis.Z;
            float heading = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(nose.X, -nose.Z)), 360f);
            string id = sm6.Settings != null && !string.IsNullOrEmpty(sm6.Settings.ShortName) ? sm6.Settings.ShortName : "SM-6";
            _snapshot.Add(new ActiveEmitter(
                sm6,
                sm6.LaunchSide,
                sm6.GlobalPosition,
                Mathf.Max(sm6.GlobalPosition.Y, 4f),
                EmitterBand.ActiveSeeker,
                emconRules.DefaultSeekerPowerKw,
                emconRules.DefaultSeekerGainDb,
                id,
                heading,
                20f));
        }

        var aams = Weapons.Aam.AamMissile.All;
        for (int i = 0; i < aams.Count; i++)
        {
            var aam = aams[i];
            if (aam == null || !GodotObject.IsInstanceValid(aam) || !aam.IsInsideTree() || !aam.Alive || !aam.PitbullActive) continue;
            if (aam.SeekerFamily != SeekerType.ActiveRf) continue;
            Vector3 nose = aam.Velocity.LengthSquared() > 1f ? aam.Velocity.Normalized() : -aam.GlobalBasis.Z;
            float heading = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(nose.X, -nose.Z)), 360f);
            string id = aam.Settings != null && !string.IsNullOrEmpty(aam.Settings.ShortName) ? aam.Settings.ShortName : "AAM";
            _snapshot.Add(new ActiveEmitter(
                aam,
                aam.LaunchSide,
                aam.GlobalPosition,
                Mathf.Max(aam.GlobalPosition.Y, 10f),
                EmitterBand.ActiveSeeker,
                emconRules.DefaultSeekerPowerKw,
                emconRules.DefaultSeekerGainDb,
                id,
                heading,
                Mathf.Clamp(aam.Settings?.SeekerConeHalfDeg ?? 45f, 1f, 180f)));
        }

        // 5b. Expendable RF Decoys (MALD active RF signature emulator)
        var decoys = DecoyDrone.All;
        for (int i = 0; i < decoys.Count; i++)
        {
            var d = decoys[i];
            if (d == null || !GodotObject.IsInstanceValid(d) || !d.IsInsideTree() || !d.EmittingRfEmulator) continue;
            Vector3 nose = d.Velocity.LengthSquared() > 1f ? d.Velocity.Normalized() : -d.GlobalBasis.Z;
            float heading = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(nose.X, -nose.Z)), 360f);
            _snapshot.Add(new ActiveEmitter(
                d,
                d.LaunchSide,
                d.GlobalPosition,
                Mathf.Max(d.GlobalPosition.Y, 5f),
                EmitterBand.ActiveSeeker,
                d.Settings.EmulatorPowerKw,
                d.Settings.EmulatorGainDb,
                "mald_rf",
                heading,
                180f));
        }

        // 6. Active Link 16 datalink terminals
        var ships = Ship.All;
        for (int i = 0; i < ships.Count; i++)
        {
            var sh = ships[i];
            if (!GodotObject.IsInstanceValid(sh) || !sh.IsInsideTree()) continue;
            if (sh is Submarine sub && sub.CurrentDepthMeters > 19f) continue;
            AddDatalink(sh, sh.Side, Mathf.Max(sh.GlobalPosition.Y + 25f, 25f), emconRules);
        }

        var helosAll = Helicopter.All;
        for (int i = 0; i < helosAll.Count; i++)
        {
            var h = helosAll[i];
            if (!GodotObject.IsInstanceValid(h) || !h.IsInsideTree() || !h.IsAirborne) continue;
            AddDatalink(h, h.Side, Mathf.Max(h.GlobalPosition.Y, 20f), emconRules);
        }

        var acList = Aircraft.Aircraft.All;
        for (int i = 0; i < acList.Count; i++)
        {
            var ac = acList[i];
            if (!GodotObject.IsInstanceValid(ac) || !ac.IsInsideTree()) continue;
            AddDatalink(ac, ac.Side, Mathf.Max(ac.GlobalPosition.Y, 20f), emconRules);
        }

        var nmesis = NmesisVehicle.All;
        for (int i = 0; i < nmesis.Count; i++)
        {
            var nm = nmesis[i];
            if (!GodotObject.IsInstanceValid(nm) || !nm.IsInsideTree()) continue;
            AddDatalink(nm, nm.Side, Mathf.Max(nm.GlobalPosition.Y + 4f, 4f), emconRules);
        }

        var jltvs = JltvVehicle.All;
        for (int i = 0; i < jltvs.Count; i++)
        {
            var jl = jltvs[i];
            if (!GodotObject.IsInstanceValid(jl) || !jl.IsInsideTree()) continue;
            AddDatalink(jl, jl.Side, Mathf.Max(jl.GlobalPosition.Y + 4f, 4f), emconRules);
        }

        var gatorUnits = GatorVehicle.All;
        for (int i = 0; i < gatorUnits.Count; i++)
        {
            var gv = gatorUnits[i];
            if (!GodotObject.IsInstanceValid(gv) || !gv.IsInsideTree() || gv.Destroyed || gv.Embarked) continue;
            AddDatalink(gv, gv.Side, Mathf.Max(gv.AntennaElevationM, 4f), emconRules);
        }
    }

    private static void AddAirborneRadar(Node3D owner, int side, Vector3 pos, float heightM, RadarSettings set)
    {
        if (set == null) return;
        var emcon = EmconController.Resolve(owner);
        GetRadarArc(emcon, out float secCenter, out float secHalf);
        if (secHalf <= 0f) return;
        string id = !string.IsNullOrEmpty(set.ShortName) ? set.ShortName : set.DisplayName;
        _snapshot.Add(new ActiveEmitter(
            owner,
            side,
            pos,
            heightM,
            EmconRules.IsFireControlRadar(set) ? EmitterBand.FireControlRadar : EmitterBand.SearchRadar,
            set.Power,
            set.AntennaGain,
            id,
            secCenter,
            secHalf));
    }

    private static void AddDatalink(Node3D unit, int side, float heightM, EmconRules rules)
    {
        if (!Link16.IsUp(unit)) return;
        _snapshot.Add(new ActiveEmitter(
            unit,
            side,
            unit.GlobalPosition,
            heightM,
            EmitterBand.Datalink,
            rules.DefaultDatalinkPowerKw,
            rules.DefaultDatalinkGainDb,
            "Link16",
            0f,
            180f));
    }

    private static void GetRadarArc(EmconController emcon, out float centerDeg, out float halfWidthDeg)
    {
        float blankHalf = emcon?.EffectiveSectorBlankHalfWidthDeg ?? 0f;
        if (blankHalf <= 0f)
        {
            centerDeg = 0f;
            halfWidthDeg = 180f;
            return;
        }
        if (blankHalf >= 180f)
        {
            centerDeg = 0f;
            halfWidthDeg = 0f;
            return;
        }
        centerDeg = Mathf.PosMod(emcon.SectorBlankCenterDeg + 180f, 360f);
        halfWidthDeg = 180f - blankHalf;
    }
}
