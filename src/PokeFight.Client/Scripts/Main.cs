using System;
using System.IO;
using System.Linq;
using Godot;
using PokeFight.Core.Combat.Movement;
using PokeFight.Core.Combat;
using PokeFight.Core.Data;

namespace PokeFight.Client;

public partial class Main : Node3D
{
    internal static readonly Color[] Sides = [new("51f2ef"), new("ff7660")];
    internal static Vector3 Point(PokemonEntity u) => new(u.Position.X * .001f, u.Position.Y * .001f, u.Position.Z * .001f);
    internal BattleWorld World { get; private set; } = null!;
    internal FighterView[] Fighters { get; private set; } = [];
    internal Camera3D Lens { get; private set; } = null!;
    internal ArenaStage Field { get; private set; } = null!;
    internal bool Finished => World.Phase == BattlePhase.Finished;
    internal bool Frozen { get; private set; }
    internal bool Stats;
    private Gimmick _trigger;
    private Controls _controls = new();
    internal Controls AimControls => _controls;
    private RivalBrain _ai = new();
    private DataRegistry _data = null!;
    private BattleHud _hud = null!;
    private readonly FighterView.Decal[] _waves = new FighterView.Decal[4];
    private readonly Vector3[] _wavePoints = new Vector3[4];
    private readonly float[] _waveAges = [2, 2, 2, 2];
    private readonly OmniLight3D[] _orbs = new OmniLight3D[4];
    private VenueCheck? _venueCheck;
    private ArenaCheck? _check;
    private TeamCheck? _teamCheck;
    private ItemCheck? _itemCheck;
    private DoublesCheck? _doublesCheck;
    private PowerCheck? _powerCheck;
    private GimmickCheck? _gimmickCheck;
    private EnvironmentCheck? _environmentCheck;

    private static string ResolveContentRoot()
    {
        static bool HasData(string? dir) =>
            !string.IsNullOrWhiteSpace(dir) &&
            File.Exists(Path.Combine(dir, "data", "generated", "pokedex.json"));

        string? exeDir = Path.GetDirectoryName(OS.GetExecutablePath());
        if (HasData(exeDir)) return Path.GetFullPath(exeDir!);

        string baseDir = AppContext.BaseDirectory;
        if (HasData(baseDir)) return Path.GetFullPath(baseDir);

        string? parentDir = Directory.GetParent(baseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))?.FullName;
        if (HasData(parentDir)) return Path.GetFullPath(parentDir!);

        return Path.GetFullPath(ProjectSettings.GlobalizePath("res://../../"));
    }

    public override void _Ready()
    {
        var repo = ResolveContentRoot();
        _data = DataRegistry.Load(Path.Combine(repo, "data"));
        string? pack = OS.GetEnvironment("POKEFIGHT_ASSET_DIR");
        _assets = new AssetManifest(string.IsNullOrWhiteSpace(pack) ? Path.Combine(repo, "external_assets") : pack, _data);
        Lens = GetNode<Camera3D>("BattleCamera");
        Field = new ArenaStage(this, Lens);
        for (int i = 0; i < 4; i++)
        {
            _waves[i] = new(this);
            _orbs[i] = new OmniLight3D { LightColor = Sides[i & 1], OmniRange = 2.6f, LightEnergy = 2, Visible = false };
            _orbs[i].AddChild(new MeshInstance3D
            {
                Layers = 2,
                Mesh = new SphereMesh { Radius = .16f, Height = .32f, RadialSegments = 8, Rings = 4 },
                MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = Sides[i & 1] * 2 },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            AddChild(_orbs[i]);
        }
        _hud = new BattleHud { Game = this };
        GetNode<CanvasLayer>("HUD").AddChild(_hud);
        ResetBattle();
        Fighters = new FighterView[4];
        for (int i = 0; i < 4; i++) Fighters[i] = new(this, _assets, World.Teams[i & 1].Roster[i / 2], Sides[i & 1]);
        int external = 0;
        foreach (var team in World.Teams) foreach (var u in team.Roster) if (Clip(u).External) external++;
        GD.Print($"Preview · external sprites {external}/12");
        if (Array.Exists(OS.GetCmdlineUserArgs(), s => s == "--arena-test")) _check = new ArenaCheck(this, _data);
        if (Array.Exists(OS.GetCmdlineUserArgs(), s => s == "--item-test")) _itemCheck = new ItemCheck(this);
        if (Array.Exists(OS.GetCmdlineUserArgs(), s => s == "--team-test")) _teamCheck = new TeamCheck(this);
        if (Array.Exists(OS.GetCmdlineUserArgs(), s => s == "--environment-test")) _environmentCheck = new EnvironmentCheck(this);
        if (Array.Exists(OS.GetCmdlineUserArgs(), s => s == "--gimmick-test")) _gimmickCheck = new GimmickCheck(this);
        if (Array.Exists(OS.GetCmdlineUserArgs(), s => s == "--power-test")) _powerCheck = new PowerCheck(this);
        if (Array.Exists(OS.GetCmdlineUserArgs(), s => s == "--doubles-test")) _doublesCheck = new(this);
        if (Array.Exists(OS.GetCmdlineUserArgs(), s => s == "--venue-test")) _venueCheck = new(this);
        InitLobby();
        InitSandbox(repo);
        InitEffectsCheck(OS.GetCmdlineUserArgs());
        GD.Print($"PokeFight.Client ready · external={Fighters[0].External}/{Fighters[1].External}");
    }

    internal void ResetBattle()
    {
        ResetControl(0);
        Setup(Mode);
        _ai = new();
        _controls = new();
        _offlineRecorded = false;
        LastFriendshipGains = null;
        LastRatingDelta = null;
        Frozen = false;
        ClearStage();
        Field.Update(Point(World.Teams[0].Roster[0]), Point(World.Teams[1].Roster[0]), 0, true);
    }

    private void ClearStage()
    {
        Array.Fill(_waveAges, 2);
        foreach (var wave in _waves) wave.Hide();
        foreach (var orb in _orbs) orb.Visible = false;
        foreach (var fighter in Fighters) fighter.Hide();
        _hud.Clear();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut) { _controls = new(); _orderSkill = null; _trigger = Gimmick.None; }
    }

    public override void _Input(InputEvent ev)
    {
        if (ev is InputEventKey { Pressed: true, Echo: false } feedback && _page == null && !Preview)
        {
            if (feedback.Keycode == Key.F7)
            {
                Reduced = !Reduced;
                _hud.ToggleEffects();
                return;
            }
            if (feedback.Keycode == Key.M && Lab != null) { ToggleSound(); return; }
        }
        if (Lab != null) { SandboxInput(ev); return; }
        if (Watching) { ReplayInput(ev); return; }
        if (_page != null) { MenuInput(ev); return; }
        if (ev is InputEventKey { Pressed: true, Echo: false } shortcut)
        {
            if (shortcut.Keycode == Key.M) { ToggleSound(); return; }
            if (Online && Finished && shortcut.Keycode == Key.P && _lastReplay != null) { Watch(_lastReplay); return; }
            if (Online && Finished && _recording != null) return;
            if (Online && (shortcut.Keycode == Key.Escape || Finished && shortcut.Keycode == Key.Enter))
            { LeaveOnline(); return; }
            if (Online && shortcut.Keycode == Key.N) return;
            if (Preview && ItemMenu < 0 && shortcut.Keycode == Key.L) { Lobby(); return; }
        }
        if (Preview && ItemMenu < 0 && ev is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click &&
            BattleHud.OnlineButton.HasPoint(click.Position)) { Lobby(); return; }
        if (Preview) { PreviewInput(ev); return; }
        if (ev is InputEventKey { Pressed: true, Echo: false } key)
        {
            switch (key.Keycode)
            {
                case Key.N: Field.Time = _offlineTime = Field.Night ? DayPhase.Noon : DayPhase.Night; return;
                case Key.V: Field.Focus = !Field.Focus; return;
                case Key.F8: Stats = !Stats; return;
                case Key.Escape: Frozen = !Frozen; ResetItemInput(); _controls = new(); return;
                case Key.Enter when Finished || Frozen: ResetBattle(); return;
            }
        }
        if (Frozen || Finished) return;
        if (World.Phase == BattlePhase.Active)
        {
            if (ev is InputEventKey { Pressed: true, Echo: false } aimKey)
            {
                if (aimKey.Keycode == Key.T) { _controls.CycleAimAssist(); _hud.ShowToast($"辅助瞄准：{_controls.AssistLabel}"); return; }
                if (aimKey.Keycode == Key.Quoteleft) { _controls.CycleLockTarget(World, LocalSide); _hud.ShowToast("已切换锁定目标"); return; }
            }
            if (ev is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Middle })
            {
                _controls.CycleAimAssist();
                _hud.ShowToast($"辅助瞄准：{_controls.AssistLabel}");
                return;
            }
            if (DoublesInput(ev) || GimmickInput(ev) || BattleItems(ev)) return;
        }
        BenchInput(ev);
        if (World.Phase == BattlePhase.Active) _controls.Receive(ev);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_testMoves != null || _auditForms != null) { TestMoveEffects(delta); return; }
        if (_labCheck != null) { SandboxTest(delta); return; }
        if (Lab != null) { SandboxTick(delta); return; }
        if (Watching) { ReplayTick(); if (_testRole != null) CheckPlayback(); return; }
        if (_page != null || Online) { NetworkTick(); return; }
        if (_venueCheck != null) { _venueCheck.Step(delta); return; }
        if (_doublesCheck != null) { _doublesCheck.Step(delta); return; }
        if (_powerCheck != null) { _powerCheck.Step(delta); return; }
        if (_gimmickCheck != null) { _gimmickCheck.Step(delta); return; }
        if (_itemCheck != null) { _itemCheck.Step(delta); return; }
        if (_teamCheck != null) { _teamCheck.Step(delta); return; }
        AdvanceBattle(delta);
    }

    internal void AdvanceBattle(double delta)
    {
        if (Frozen || Finished) return;
        if (Preview) { World.Step(); if (!Preview) ResetItemInput(); return; }
        _check?.BeforeTick();
        var before = Point(World.Units[LocalSide]);
        World.Step([ReadPlayer(), World.Doubles ? _doubleRival.Decide(World, World.Controlled(1), default) : _ai.Decide(World)]);
        FollowControl();
        RenderStep(delta, before);
    }

    private FrameInput ReadPlayer()
    {
        var player = World.Units[LocalSide];
        var rival = Rival(LocalSide);
        var input = World.Phase == BattlePhase.Active ? _controls.Read(Lens, player, rival, World, LocalSide) : default;
        input = input with { PartnerLead = LocalSide != PlayerSeat, PartnerSkill = _orderSkill, Stance = Stance, GimmickTrigger = _trigger, SwitchTo = _switch, PivotTo = _pivot, ItemSlot = _item, ItemTarget = _target };
        _orderSkill = null;
        _trigger = Gimmick.None;
        _item = null; _target = 0;
        _switch = _pivot = null;
        return input;
    }

    private void RenderStep(double delta, Vector3 before)
    {
        if (World.Phase != BattlePhase.Active) ResetItemInput();
        if (World.Phase != BattlePhase.Active && World.Events.Count != 0) _controls = new();
        if (World.Phase is BattlePhase.FaintSwitchPause or BattlePhase.SwitchReady && World.Events.Count == 0) return;
        foreach (var orb in _orbs) orb.Visible = false;
        for (int index = 0; index < World.Events.Count; index++)
        {
            var ev = World.Events[index];
            if (ev.Action == "switch") { SyncFighters(); if (Online || Watching) Cry(ev.Slot); }
            if (ev.Action is "SpriteFormChanged" or "terastallize")
            {
                SyncFighters(); Fighters[ev.Slot].Transformation.Start(ev.Action == "SpriteFormChanged", World.ActiveTicks / 60f);
                if (ev.Action == "SpriteFormChanged") Cry(ev.Slot);
            }
            if (ev.Action == "spawn_hitbox")
            {
                _wavePoints[ev.Slot] = new(ev.Point.X * .001f, 0, ev.Point.Z * .001f);
                _waveAges[ev.Slot] = 0;
            }
            if (ev.Action == "projectile")
            {
                _orbs[ev.Slot].Position = new(ev.Point.X * .001f, .85f, ev.Point.Z * .001f);
                _orbs[ev.Slot].Visible = true;
            }
            _hud.Feedback(ev, before, World.HitAt(index));
        }
        for (int i = 0; i < 4; i++)
        {
            _waveAges[i] += (float)delta;
            if (_waveAges[i] < .34f) _waves[i].Show(_wavePoints[i], Mathf.Min(9, _waveAges[i] * 28), new("ffbd4e"), 4);
            else _waves[i].Hide();
        }
        _hud.Update((float)delta);
        _check?.AfterTick();
    }

    public override void _Process(double delta)
    {
        if (_page != null) { CaptureSandbox(); return; }
        if (Preview) { _hud.QueueRedraw(); return; }
        SyncFighters();
        float dt = Frozen || Choosing || World.Phase == BattlePhase.SwitchReady ? 0 : (float)delta;
        if (Watching) ReplayCamera((float)delta);
        UpdateMotion(delta);
        FrameBattle(dt);
        _hud.UpdateShake(dt);
        for (int i = 0; i < World.Units.Count; i++)
        {
            if (World.Doubles && World.Units[i].Hp == 0) { Fighters[i].Hide(); continue; }
            Fighters[i].Update(World.Units[i], Rival(i), World.ActiveTicks / 60f, dt, World.Teams[i], World.Side(i & 1), DisplayPoint(i), i == LocalSide && LocalMotion.IsDodging, i, World);
        }
        if (World.Phase == BattlePhase.Finished && !Online && !Watching && Lab == null && !_offlineRecorded && _testRole == null)
        {
            _offlineRecorded = true;
            bool won = World.Winner == (LocalSide & 1);
            LastFriendshipGains = _profile.RecordOfflineMatch(won, World.Teams[LocalSide].Members.Select(m => m.Build.Species.Id));
        }
        if (Finished && !Frozen) _hud.Update(dt);
        _hud.QueueRedraw();
        _check?.Rendered();
        _environmentCheck?.Rendered();
        _venueCheck?.Rendered();
        CaptureSandbox();
    }
}
