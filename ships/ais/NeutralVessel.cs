using Godot;
using NavalWargame.Ships.Vision;

namespace NavalWargame.Ships.Ais;

/// <summary>
/// Spawns neutral civilian shipping clutter (`Side = VisionRules.NeutralSide`) with clean procedural
/// placeholder 3D hull/superstructure shapes (container merchant, oil tanker, or fishing trawler),
/// AIS transponder, radar echo, and acoustic signature.
/// </summary>
public static class NeutralVessel
{
    private const string WarshipRadarFit = "res://sensors/radar/classes/placeholder_warship_radar.tres";
    private const string MerchantMob = "res://ships/mobility/placeholder_warship_mobility.tres";
    private static int _counter;

    /// <summary>Spawns one neutral civilian vessel on <see cref="VisionRules.NeutralSide"/> with AIS enabled.</summary>
    public static Ship Spawn(
        Node parent,
        AisVesselType type,
        Vector3 worldPos,
        float headingDeg,
        float speedKn,
        string vesselName = null,
        string mmsi = null,
        AisMode aisMode = AisMode.Normal)
    {
        if (parent == null || !GodotObject.IsInstanceValid(parent)) return null;
        _counter++;

        (float len, float beam, float draft, string defaultPrefix) = type switch
        {
            AisVesselType.Tanker => (195f, 32f, 11f, "MT"),
            AisVesselType.Fishing => (42f, 9.5f, 4.2f, "FV"),
            _ => (150f, 24f, 8.5f, "MV"),
        };

        string vName = string.IsNullOrEmpty(vesselName) ? $"{defaultPrefix} NEUTRAL {_counter:00}" : vesselName;
        string vMmsi = string.IsNullOrEmpty(mmsi) ? $"366{_counter:000000}" : mmsi;
        float speedMs = speedKn * 0.514444f;

        var ship = new Ship
        {
            Name = vName.Replace(' ', '_'),
            Side = VisionRules.NeutralSide,
            Length = len,
            Beam = beam,
            Draft = draft,
            ModelPath = type == AisVesselType.Merchant && ResourceLoader.Exists("res://assets/ships/cargo_ship/cargo_ship.gltf")
                ? "res://assets/ships/cargo_ship/cargo_ship.gltf"
                : "",
            Speed = speedMs,
            TargetSpeed = speedMs,
            HeadingDeg = headingDeg,
            MobilityPath = MerchantMob,
            RadarPath = WarshipRadarFit,
            GasTurbineOverride = false,
            Position = worldPos with { Y = 0f },
        };
        parent.AddChild(ship);
        ship.GlobalPosition = worldPos with { Y = 0f };
        ship.OrderHeading(headingDeg);

        // Civilian vessels don't run military search/fire-control radars — keep military radar emitters off
        Sensors.Emcon.EmconController.For(ship).SetState(Sensors.Emcon.EmconState.Alpha);

        // Attach AIS transponder
        var ais = new AisTransponder
        {
            Name = "AisTransponder",
            OwnerShip = ship,
            Mode = aisMode,
            VesselType = type,
            Mmsi = vMmsi,
            VesselName = vName,
        };
        ship.AddChild(ais);

        // Add okay-looking procedural placeholder superstructure in non-headless mode
        if (DisplayServer.GetName() != "headless")
            if (string.IsNullOrEmpty(ship.ModelPath))
            BuildPlaceholderSuperstructure(ship, type, len, beam);

        return ship;
    }

    private static void BuildPlaceholderSuperstructure(Ship ship, AisVesselType type, float len, float beam)
    {
        var root = new Node3D { Name = "CivilianPlaceholder" };
        ship.AddChild(root);

        var hullMat = new StandardMaterial3D
        {
            AlbedoColor = type switch
            {
                AisVesselType.Tanker => new Color(0.28f, 0.14f, 0.14f),
                AisVesselType.Fishing => new Color(0.18f, 0.30f, 0.44f),
                _ => new Color(0.16f, 0.20f, 0.25f),
            },
            Roughness = 0.78f,
        };
        var bridgeMat = new StandardMaterial3D { AlbedoColor = new Color(0.92f, 0.92f, 0.90f), Roughness = 0.65f };
        var funnelMat = new StandardMaterial3D { AlbedoColor = new Color(0.76f, 0.22f, 0.14f), Roughness = 0.7f };

        // Main hull block (slightly higher freeboard than default Ship placeholder)
        AddBox(root, new Vector3(beam * 0.92f, 5.5f, len * 0.88f), new Vector3(0f, 2.75f, 0f), hullMat);

        // Aft white accommodation block + funnel
        float bridgeZ = type == AisVesselType.Fishing ? -len * 0.12f : len * 0.30f;
        float bridgeH = type == AisVesselType.Fishing ? 6.5f : 13.5f;
        AddBox(root, new Vector3(beam * 0.78f, bridgeH, len * 0.14f), new Vector3(0f, 5.5f + bridgeH * 0.5f, bridgeZ), bridgeMat);
        AddBox(root, new Vector3(beam * 0.22f, 5.5f, len * 0.05f), new Vector3(0f, 5.5f + bridgeH + 2.2f, bridgeZ + len * 0.03f), funnelMat);

        if (type == AisVesselType.Merchant)
        {
            // Colorful container stacks forward of bridge
            Color[] palette = { new(0.68f, 0.22f, 0.16f), new(0.18f, 0.38f, 0.58f), new(0.22f, 0.46f, 0.30f), new(0.74f, 0.52f, 0.16f) };
            for (int row = 0; row < 4; row++)
            {
                var cMat = new StandardMaterial3D { AlbedoColor = palette[row % palette.Length], Roughness = 0.72f };
                float z = -len * 0.30f + row * (len * 0.14f);
                AddBox(root, new Vector3(beam * 0.80f, 6.2f, len * 0.115f), new Vector3(0f, 5.5f + 3.1f, z), cMat);
            }
        }
        else if (type == AisVesselType.Tanker)
        {
            // Deck manifold & central catwalk piping
            var deckMat = new StandardMaterial3D { AlbedoColor = new Color(0.45f, 0.16f, 0.14f), Roughness = 0.82f };
            var pipeMat = new StandardMaterial3D { AlbedoColor = new Color(0.72f, 0.74f, 0.76f), Roughness = 0.55f };
            AddBox(root, new Vector3(beam * 0.88f, 0.8f, len * 0.62f), new Vector3(0f, 5.9f, -len * 0.08f), deckMat);
            AddBox(root, new Vector3(2.2f, 1.4f, len * 0.56f), new Vector3(0f, 6.8f, -len * 0.08f), pipeMat);
        }
        else
        {
            // Fishing trawler aft gantry A-frame
            var gantryMat = new StandardMaterial3D { AlbedoColor = new Color(0.84f, 0.64f, 0.16f), Roughness = 0.6f };
            AddBox(root, new Vector3(beam * 0.72f, 0.9f, 1.2f), new Vector3(0f, 11.5f, len * 0.32f), gantryMat);
        }
    }

    private static void AddBox(Node3D parent, Vector3 size, Vector3 pos, StandardMaterial3D mat)
    {
        var mi = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = mat,
            Position = pos,
        };
        parent.AddChild(mi);
    }
}
