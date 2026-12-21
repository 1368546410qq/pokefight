using PokeFight.Core.Formulas;

namespace PokeFight.Core.Combat;

public sealed class SideConditions
{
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
        var weather = id switch
        {
            "sunnyday" or "drought" => Weather.Sun,
            "desolateland" => Weather.HarshSun,
            "raindance" or "drizzle" => Weather.Rain,
            "primordialsea" => Weather.HeavyRain,
            "sandstorm" or "sandstream" => Weather.Sandstorm,
            "hail" or "snowscape" or "snowwarning" => Weather.Snow,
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
        if (b.Item == "choicescarf") speed = speed * 3 / 2;
        if (Side(u.Team).Tailwind > 0) speed *= 2;
        if ((Weather, b.Ability) is (Weather.Sun or Weather.HarshSun, "chlorophyll") or
            (Weather.Rain or Weather.HeavyRain, "swiftswim") or (Weather.Sandstorm, "sandrush") or (Weather.Snow, "slushrush") ||
            Terrain == Terrain.Electric && !u.IsAirborne && b.Ability == "surgesurfer") speed *= 2;
        return speed;
    }

    // Integrate after movement and impacts. A newly cast field starts its own two-second pulse.
    private void FinishEnvironment()
    {
        if (TrickRoomTicks > 0 && ActiveTicks > _roomStart) TrickRoomTicks--;
        foreach (var side in _sides.Values) side.Advance(ActiveTicks);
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
