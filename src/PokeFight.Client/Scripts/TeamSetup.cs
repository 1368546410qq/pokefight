using Godot;
using System;
using System.Linq;
using PokeFight.Core.Combat;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Combat.Switching;
using PokeFight.Core.Formulas;

namespace PokeFight.Client;

internal static class SpriteForms
{
    internal static string SpriteId(this PokemonEntity unit) => unit.IsGigantamax ? unit.Build.Species.GmaxForm! : unit.DisguiseBroken && unit.Build.Species.Id == "mimikyu"
        ? "mimikyubusted" : unit.Build.Species.Id;
}

public partial class Main
{
    private ArenaId _offlineMap = ArenaId.Creek;
    private DayPhase _offlineTime;
    internal bool ClimateTeam { get; private set; }
    internal bool UseCustomTeam { get; private set; }
    private AssetManifest _assets = null!;
    internal int Mode { get; private set; } = 3;
    internal int Hover { get; private set; } = -1;
    private int? _switch, _pivot;
    private readonly string?[] _tera = new string?[6];
    internal bool FreeBattle { get; private set; }
    internal bool GmaxCharizard { get; private set; }
    private readonly bool[] _blast = new bool[6];
    internal bool Preview => World.Phase == BattlePhase.TeamPreview;
    internal bool Choosing => World.Phase == BattlePhase.FaintSwitchPause;
    private static readonly Key[] Picks = [Key.Key1, Key.Key2, Key.Key3, Key.Key4, Key.Key5, Key.Key6];
    private static readonly Key[] Bench = [Key.F1, Key.F2, Key.F3, Key.F4, Key.F5];

    internal SpriteClip Clip(PokemonEntity u) => _assets.BattleSprite(u.Build.Species, u.SpriteId(), AnimState.Idle);

    private void Setup(int count, int remainingTicks = BattleWorld.PreviewTicks)
    {
        ResetItemInput();
        Mode = count;
        World = new BattleWorld(_data, ArenaMaps.Get(_offlineMap), durabilityPercent: 300, seed: 7, trainerItemsEnabled: BagEnabled, gimmicks: FreeBattle ? GimmickRuleSet.FreeForAll : null);
        TeamMember Member(string id, string a, string b, string c, string d, string ability = "", string item = "") =>
            new(new Combatant(_data.Species[id], _data.Natures["hardy"]) { Ability = ability, Item = item, Gigantamax = id == "charizard" && GmaxCharizard }, a, b, c, d);
        Field.Bind(World, _offlineMap, _offlineTime);
        TeamMember[] players = UseCustomTeam && _roster.Length == 6
            ? _roster.Select(s => (s with { Friendship = _profile.GetFriendship(s.Species) }).ToMember(_data)).ToArray()
            : ClimateTeam ? [
            Member("absol","trickroom","psychicterrain","suckerpunch","willowisp","pressure"),
            Member("scizor","sandstorm","reflect","tailwind","uturn","swarm"),
            Member("greninja","snowscape","auroraveil","blizzard","grassyterrain","torrent"),
            Member("galvantula","raindance","thunder","electricterrain","thunderwave"),
            Member("tentacruel","mistyterrain","lightscreen","toxic","watergun","waterabsorb"),
            Member("charizard","sunnyday","solarbeam","hurricane","flamethrower","blaze")
        ] : [
            Member("absol","suckerpunch","aurasphere","thunderbolt","earthquake"),
            Member("scizor","uturn","protect","stealthrock","aurasphere"),
            Member("greninja","flipturn","aurasphere","spikes","uturn"),
            Member("galvantula","voltswitch","stickyweb","thunderbolt","protect"),
            Member("tentacruel","toxicspikes","rapidspin","aurasphere","protect"),
            Member("charizard","fly","earthquake","defog","aurasphere",item:"heavydutyboots")
        ];
        if (count == 4 && !ClimateTeam && !UseCustomTeam)
        {
            players[0] = Member("absol", "earthquake", "aurasphere", "fakeout", "protect");
            players[1] = Member("scizor", "helpinghand", "wideguard", "followme", "aurasphere");
            players[2] = Member("greninja", "surf", "quickguard", "fakeout", "aurasphere");
            players[3] = Member("galvantula", "discharge", "ragepowder", "thunderbolt", "protect");
        }
        for (int i = 0; i < players.Length; i++) if (_blast[i] && players[i].Moves.Length > 3) players[i].Moves[3] = "terablast";
        World.BeginPreview(players, [
            Member("arcanine","aurasphere","thunderbolt","earthquake","protect","intimidate"),
            Member("garchomp","earthquake","stealthrock","aurasphere","protect"),
            Member("pikachu","thunderbolt","voltswitch","aurasphere","protect"),
            Member("ferrothorn","aurasphere","spikes","earthquake","protect"),
            Member("gengar","thunderbolt","toxicspikes","aurasphere","protect"),
            Member("blastoise","aurasphere","rapidspin","earthquake","protect")
        ], count, remainingTicks);
        EquipItems();
        for (int i = 0; i < _tera.Length; i++) if (_tera[i] is { } type) World.ConfigureTera(0, i, type);
        World.ConfirmTeam(1, Enumerable.Range(0, count).ToArray());
        _switch = _pivot = null;
        Hover = -1;
    }

    private void Pick(int index)
    {
        var order = World.Teams[0].Order.ToList();
        if (!order.Remove(index) && order.Count < Mode) order.Add(index);
        World.ConfirmTeam(0, order.ToArray(), false);
    }

    private void ChangePreset(bool rules)
    {
        var order = World.Teams[0].Order.ToArray();
        if (rules) FreeBattle = !FreeBattle; else GmaxCharizard = !GmaxCharizard;
        Setup(Mode, World.PauseTicks);
        World.ConfirmTeam(0, order, false);
    }
    private void ToggleLoadout()
    {
        var picks = World.Teams[0].Order.ToArray();
        if (UseCustomTeam) { UseCustomTeam = false; ClimateTeam = false; }
        else { ClimateTeam = !ClimateTeam; }
        Setup(Mode, World.PauseTicks);
        World.ConfirmTeam(0, picks, false);
    }

    private void PreviewInput(InputEvent ev)
    {
        if (ItemMenu < 0 && (ev is InputEventKey { Pressed: true, Echo: false, Keycode: Key.B } ||
            ev is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } editClick &&
            BattleHud.EditTeamButton.HasPoint(editClick.Position)))
        {
            Builder(0, returnToOffline: true);
            return;
        }
        if (ItemMenu < 0 && (ev is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F6 } ||
            ev is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } entry &&
            BattleHud.SandboxButton.HasPoint(entry.Position)))
        {
            OpenSandbox();
            return;
        }
        if (PreviewItems(ev)) return;
        if (ev is InputEventKey { Pressed: true, Echo: false, Keycode: Key.A or Key.N } ||
            ev is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mouse &&
            (BattleHud.MapButton.HasPoint(mouse.Position) || BattleHud.TimeButton.HasPoint(mouse.Position)))
        {
            bool map = ev is InputEventKey k ? k.Keycode == Key.A : BattleHud.MapButton.HasPoint(((InputEventMouseButton)ev).Position);
            if (map) _offlineMap = (ArenaId)(((int)_offlineMap + 1) % ArenaStage.Names.Length);
            else _offlineTime = (DayPhase)(((int)_offlineTime + 1) % ArenaStage.Times.Length);
            var order = World.Teams[0].Order.ToArray();
            Setup(Mode, World.PauseTicks);
            World.ConfirmTeam(0, order, false);
            Field.Update(Point(World.Teams[0].Roster[0]), Point(World.Teams[1].Roster[0]), 0, true);
            return;
        }
        if (ev is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown or MouseButton.Middle } change)
        {
            int card = BattleHud.CardAt(change.Position);
            if (card < 0) return;
            if (change.ButtonIndex == MouseButton.Middle)
            {
                _blast[card] = !_blast[card];
                var order = World.Teams[0].Order.ToArray();
                Setup(Mode, World.PauseTicks);
                World.ConfirmTeam(0, order, false);
            }
            else
            {
                var types = _data.TypeChart.Keys.Order(StringComparer.Ordinal).ToArray();
                int current = Array.IndexOf(types, World.Teams[0].Roster[card].PlannedTera);
                string type = types[(current + types.Length + (change.ButtonIndex == MouseButton.WheelUp ? -1 : 1)) % types.Length];
                if (World.ConfigureTera(0, card, type)) _tera[card] = type;
            }
            Hover = card;
            return;
        }
        var picks = World.Teams[0].Order;
        if (ev is InputEventKey { Pressed: true, Echo: false } key)
        {
            int index = Array.IndexOf(Picks, key.Keycode);
            if (index >= 0) Pick(index);
            else if (key.Keycode is Key.P or Key.Y) ChangePreset(key.Keycode == Key.P);
            else if (key.Keycode == Key.T) ToggleLoadout();
            else if (key.Keycode == Key.D && Mode != 4) Setup(4);
            else if (key.Keycode == Key.Tab) Setup(Mode == 3 ? 6 : 3);
            else if (key.Keycode == Key.Enter) World.ConfirmTeam(0, picks.ToArray());
            else if (key.Keycode == Key.Backspace && picks.Count > 0) Pick(picks[^1]);
        }
        if (ev is InputEventMouseMotion motion) Hover = BattleHud.CardAt(motion.Position);
        if (ev is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click)
        {
            var point = click.Position;
            int index = BattleHud.CardAt(point);
            if (index >= 0) Pick(index);
            else if (BattleHud.RuleButton.HasPoint(point)) ChangePreset(true);
            else if (BattleHud.FactorButton.HasPoint(point)) ChangePreset(false);
            else if (BattleHud.Loadout.HasPoint(point)) ToggleLoadout();
            else if (BattleHud.Confirm.HasPoint(point)) World.ConfirmTeam(0, picks.ToArray());
            else if (BattleHud.Three.HasPoint(point) && Mode != 3) Setup(3);
            else if (BattleHud.Four.HasPoint(point) && Mode != 4) Setup(4);
            else if (BattleHud.Six.HasPoint(point) && Mode != 6) Setup(6);
        }
    }

    private void BenchInput(InputEvent ev)
    {
        int index = ev switch
        {
            InputEventKey { Pressed: true, Echo: false } key => Array.IndexOf(Bench, key.Keycode) + 1,
            InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mouse => BattleHud.ReserveAt(mouse.Position),
            _ => 0
        };
        if (index == 0 || !World.Teams[LocalSide].Available(index)) return;
        if (!Choosing && ev is InputEventWithModifiers { CtrlPressed: true })
            _pivot = World.Teams[LocalSide].PivotChoice == index ? 0 : index;
        else _switch = index;
    }

    private void SyncFighters()
    {
        for (int i = 0; i < Fighters.Length; i++)
        {
            if (i >= World.Units.Count) { Fighters[i].Hide(); continue; }
            var unit = World.Units[i];
            Fighters[i].Bind(_assets, unit);
        }
    }
}
