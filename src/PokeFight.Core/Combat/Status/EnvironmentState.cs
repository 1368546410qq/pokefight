using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat;

public sealed class SideConditions
{
    internal bool HealReplacement { get; set; }
    internal string? ResidualType { get; set; }
    internal long ResidualStart { get; set; }
    internal int Safeguard, Mist, LuckyChant;
    public int WideGuard { get; internal set; }
    public int QuickGuard { get; internal set; }
    internal void AdvanceGuards()
    {
        if (Safeguard > 0) Safeguard--;
        if (Mist > 0) Mist--;
        if (LuckyChant > 0) LuckyChant--;
        if (WideGuard > 0) WideGuard--;
        if (QuickGuard > 0) QuickGuard--;
    }
    public int Tailwind { get; internal set; }
    public int Reflect { get; internal set; }
    public int LightScreen { get; internal set; }
    public int AuroraVeil { get; internal set; }
    internal void ClearScreens() => Reflect = LightScreen = AuroraVeil = 0;
    private long _tailwindStart, _reflectStart, _lightStart, _veilStart;
    internal void Start(string id, int duration, long now)
    {
        switch (id)
        {
            case "tailwind": Tailwind = duration; _tailwindStart = now; break;
            case "reflect": Reflect = duration; _reflectStart = now; break;
            case "lightscreen": LightScreen = duration; _lightStart = now; break;
            case "auroraveil": AuroraVeil = duration; _veilStart = now; break;
        }
    }
    internal void Advance(long now)
    {
        if (Tailwind > 0 && now > _tailwindStart) Tailwind--;
        if (Reflect > 0 && now > _reflectStart) Reflect--;
        if (LightScreen > 0 && now > _lightStart) LightScreen--;
        if (AuroraVeil > 0 && now > _veilStart) AuroraVeil--;
    }
}

public sealed partial class BattleWorld
{
    private long _weatherStart, _terrainStart, _roomStart;
    private Weather _weather;
    private Terrain _terrain;
    private readonly Dictionary<int, SideConditions> _sides = [];
    public event Action<Weather>? OnWeatherChanged;
    public event Action<Terrain>? OnTerrainChanged;
    private long _gravityStart;
    private long _fairyLockUntil, _waterSportUntil, _mudSportUntil, _wonderRoomUntil, _ionDelugeUntil, _magicRoomUntil;
    public int GravityTicks { get; private set; }
    private void SetGravity(int duration)
    {
        _gravityStart = ActiveTicks;
        GravityTicks = duration;
        foreach (var u in _units)
        {
            u.Build = u.Build with { Gravity = duration > 0 };
            if (u.Skills.HighAir || u.Skills.Cast?.Move.Id is "fly" or "bounce" or "skydrop") u.Skills.Cast = null;
            u.Place(_arena, new(u.Position.X, u.Position.Z));
        }
    }
    public int WeatherTicks { get; private set; }
    public int TerrainTicks { get; private set; }
    public int TrickRoomTicks { get; private set; }
    public const int FieldDuration = 30 * TickRate;
    public Weather Weather { get => _weather; set => SetWeather(value); }
    public Terrain Terrain { get => _terrain; set => SetTerrain(value); }
    public SideConditions Side(int team)
    {
        if (!_sides.TryGetValue(team, out var side)) _sides.Add(team, side = new());
        return side;
    }

    public void SetWeather(Weather weather, int ticks = FieldDuration)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ticks);
        _weatherStart = ActiveTicks;
        WeatherTicks = weather == Weather.Clear ? 0 : ticks;
        if (_weather == weather) return;
        _weather = weather;
        OnWeatherChanged?.Invoke(weather);
    }

    public void SetTerrain(Terrain terrain, int ticks = FieldDuration)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ticks);
        _terrainStart = ActiveTicks;
        TerrainTicks = terrain == Terrain.None ? 0 : ticks;
        if (_terrain == terrain) return;
        _terrain = terrain;
        OnTerrainChanged?.Invoke(terrain);
    }

    private void ApplyField(PokemonEntity source, string id)
    {
        var b = source.Build;
        var side = Side(source.Team);
        if (id == "wideguard") { side.WideGuard = 90; return; }
        if (id == "quickguard") { side.QuickGuard = 90; return; }
        var weather = id switch
        {
            "sunnyday" or "drought" => Weather.Sun,
            "desolateland" => Weather.HarshSun,
            "raindance" or "drizzle" => Weather.Rain,
            "primordialsea" => Weather.HeavyRain,
            "sandstorm" or "sandstream" => Weather.Sandstorm,
            "hail" or "snowscape" or "snowwarning" or "chillyreception" => Weather.Snow,
            "deltastream" => Weather.StrongWinds,
            _ => Weather.Clear
        };
        if (weather != Weather.Clear)
        {
            bool extended = (weather, b.Item) is (Weather.Rain, "damprock") or (Weather.Sun, "heatrock")
                or (Weather.Sandstorm, "smoothrock") or (Weather.Snow, "icyrock");
            SetWeather(weather, extended ? 45 * TickRate : FieldDuration);
            return;
        }
        var terrain = id switch
        {
            "electricterrain" or "electricsurge" or "hadronengine" => Terrain.Electric,
            "grassyterrain" or "grassysurge" => Terrain.Grassy,
            "mistyterrain" or "mistysurge" => Terrain.Misty,
            "psychicterrain" or "psychicsurge" => Terrain.Psychic,
            _ => Terrain.None
        };
        if (terrain != Terrain.None)
        {
            SetTerrain(terrain, b.Item == "terrainextender" ? 45 * TickRate : FieldDuration);
            return;
        }
        int duration = b.Item == "lightclay" ? 45 * TickRate : FieldDuration;
        switch (id)
        {
            case "fairylock": _fairyLockUntil = ActiveTicks + 120; break;
            case "watersport": _waterSportUntil = ActiveTicks + FieldDuration; break;
            case "mudsport": _mudSportUntil = ActiveTicks + FieldDuration; break;
            case "iondeluge": _ionDelugeUntil = ActiveTicks + 120; break;
            case "magicroom": _magicRoomUntil = _magicRoomUntil > ActiveTicks ? 0 : ActiveTicks + FieldDuration; break;
            case "wonderroom": _wonderRoomUntil = _wonderRoomUntil > ActiveTicks ? 0 : ActiveTicks + FieldDuration; break;
            case "safeguard": side.Safeguard = FieldDuration; break;
            case "mist": side.Mist = FieldDuration; break;
            case "luckychant": side.LuckyChant = FieldDuration; break;
            case "gravity": SetGravity(FieldDuration); break;
            case "haze":
                foreach (var u in _units) u.Build = u.Build with { Stages = default };
                break;
            case "trickroom":
                TrickRoomTicks = TrickRoomTicks > 0 ? 0 : 20 * TickRate;
                _roomStart = ActiveTicks;
                break;
            case "tailwind": side.Start(id, 24 * TickRate, ActiveTicks); break;
            case "lightscreen" or "reflect":
            case "auroraveil" when Weather == Weather.Snow:
                side.Start(id, duration, ActiveTicks);
                break;
            case "stealthrock" or "spikes" or "toxicspikes" or "stickyweb" when _teams.Length != 0:
                _teams[1 - source.Team].Hazards.Add(id);
                break;
        }
    }

    private int SpeedFor(PokemonEntity u)
    {
        var b = u.Build;
        // Mirror the unboosted stat about 100. Stages and allied boosts keep their sign.
        int speed = TrickRoomTicks > 0 ? Math.Max(1, 200 - b.Stats.Spe) : b.Stats.Spe;
        speed = StatStages.Apply(speed, b.Stages.Spe);
        if (!u.IsDynamaxed && !SuppressItem(u) && b.Item == "choicescarf") speed = speed * 3 / 2;
        if (Side(u.Team).Tailwind > 0) speed *= 2;
        if ((Weather, b.Ability) is (Weather.Sun or Weather.HarshSun, "chlorophyll") or
            (Weather.Rain or Weather.HeavyRain, "swiftswim") or (Weather.Sandstorm, "sandrush") or (Weather.Snow, "slushrush") ||
            Terrain == Terrain.Electric && !u.IsAirborne && b.Ability == "surgesurfer") speed *= 2;
        return speed;
    }

    // Integrate after movement and impacts. A newly cast field starts its own two-second pulse.
    private void FinishEnvironment()
    {
        if (GravityTicks > 0 && ActiveTicks > _gravityStart && --GravityTicks == 0) SetGravity(0);
        if (TrickRoomTicks > 0 && ActiveTicks > _roomStart) TrickRoomTicks--;
        foreach (var side in _sides.Values) side.Advance(ActiveTicks);
        for (int i = 0; i < _units.Count; i++)
        {
            var u = _units[i];
            var side = Side(u.Team);
            if (side.ResidualType is not { } type) continue;
            long age = ActiveTicks - side.ResidualStart;
            if (age > 0 && age % 360 == 0 && !u.Build.HasType(type)) Residual(i, "gmax", u.MaxHp / 6);
        }
        foreach (var side in _sides.Values) if (ActiveTicks - side.ResidualStart >= 1440) side.ResidualType = null;
        long weatherAge = ActiveTicks - _weatherStart, terrainAge = ActiveTicks - _terrainStart;
        bool sand = Weather == Weather.Sandstorm && weatherAge > 0 && weatherAge % 120 == 0;
        bool grass = Terrain == Terrain.Grassy && terrainAge > 0 && terrainAge % 120 == 0;
        for (int i = 0; i < _units.Count && (sand || grass); i++)
        {
            var u = _units[i];
            var b = u.Build;
            if (sand && !b.HasType("Rock") && !b.HasType("Steel") && !b.HasType("Ground") &&
                b.Ability is not ("sandveil" or "sandrush" or "sandforce" or "overcoat") && b.Item != "safetygoggles")
                Residual(i, "sandstorm", u.MaxHp / 16);
            if (grass && !u.IsAirborne) u.Heal(Math.Max(1, u.MaxHp / 16));
        }
        if (weatherAge > 0 && WeatherTicks > 0 && --WeatherTicks == 0) Weather = Weather.Clear;
        if (terrainAge > 0 && TerrainTicks > 0 && --TerrainTicks == 0) Terrain = Terrain.None;
    }
}
