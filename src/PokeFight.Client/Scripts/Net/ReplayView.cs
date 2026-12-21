using System;
using System.IO;
using System.Linq;
using Godot;
using PokeFight.Core.Combat;
using PokeFight.Core.Net;
using PokeFight.Core.Replay;
using File = System.IO.File;

namespace PokeFight.Client;

public partial class Main
{
    private ReplayRecorder? _recording;
    private ReplayPlayer? _playback;
    private string? _lastReplay;
    private int _speed = 1;
    internal bool Watching => _playback != null;
    internal string ReplayLabel => _playback is { } r ? $"{(Frozen ? "已暂停" : "录像")}  ×{_speed}    {r.Played} / {r.Total}" : "";
    internal string OnlineResult => _recording != null ? "正在核对结果…" : _lastReplay == null ? "保存失败    Enter 返回" : "P 观看录像    Enter 返回大厅";
    private string ReplayFolder => _testRole == null ? ProjectSettings.GlobalizePath("user://replays") : _folder;
    private void SaveReplay()
    {
        try
        {
            Directory.CreateDirectory(ReplayFolder);
            var name = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff") + $"_6v{World.TeamSize}_P{LocalSide + 1}.pfr";
            var path = Path.Combine(ReplayFolder, name);
            using (var output = File.Create(path + ".tmp")) _recording!.Save(output);
            File.Move(path + ".tmp", path);
            _lastReplay = path;
            GD.Print($"Replay saved {path} tick={World.Tick} winner={World.Winner}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { GD.PushWarning(e.Message); }
        finally { _recording = null; }
    }
    private void ReplayList()
    {
        Page("对战录像", "本机记录    /    双击条目播放    ·    需要相同版本的战斗数据", "返回大厅", () => Lobby());
        PanelAt(130, 114, 1020, 510);
        var list = Place(new ItemList { AllowReselect = true }, 160, 150, 960, 366);
        try
        {
            Directory.CreateDirectory(ReplayFolder);
            var paths = Directory.EnumerateFiles(ReplayFolder, "*.pfr").OrderDescending().ToArray();
            foreach (string path in paths) list.AddItem(Path.GetFileNameWithoutExtension(path).Replace('_', ' '));
            if (paths.Length == 0) { Caption("联机对局结算后会自动保存录像", 235, 290, 810, 22, Soft, true); return; }
            list.Select(0);
            list.ItemActivated += i => Watch(paths[i]);
            ActionButton("播放选中录像", 850, 545, 270, () => { if (list.GetSelectedItems() is [int i]) Watch(paths[i]); }, true);
            Caption($"共 {paths.Length} 场    ·    user://replays", 165, 551, 660);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Lobby(e.Message); }
    }
    private void Watch(string path)
    {
        try
        {
            var playback = new ReplayPlayer(File.OpenRead(path), _data);
            _playback?.Dispose(); _playback = playback;
            if (!Online) { _offlineBag = BagEnabled; _offlineNight = Field.Night; }
            Online = false; ClosePage(); Frozen = false; _speed = 1;
            BindMatch(playback.World, playback.Start, playback.Side);
        }
        catch (Exception e) { StopWatching("无法加载录像，" + e.Message); }
    }
    private void StopWatching(string reason = "")
    {
        if (_playback != null || Online)
        {
            _playback?.Dispose(); _playback = null; Online = false; LocalSide = 0;
            BagEnabled = _offlineBag; Field.Night = _offlineNight; _cry.Stop(); ResetBattle();
        }
        if (reason != "") Lobby(reason); else ReplayList();
    }
    private void ReplayInput(InputEvent ev)
    {
        if (ev is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel)
            Field.Pan(Vector3.Zero, wheel.ButtonIndex == MouseButton.WheelUp ? -1.5f : 1.5f);
        if (ev is not InputEventKey { Pressed: true, Echo: false } key) return;
        switch (key.Keycode)
        {
            case Key.Escape: case Key.Enter when Finished: StopWatching(); break;
            case Key.Space when !Finished: Frozen = !Frozen; break;
            case Key.Tab: _speed = _speed == 4 ? 1 : _speed * 2; break;
            case Key.Home: Field.Update(Point(World.Units[0]), Point(World.Units[1]), 0, true); break;
            case Key.M: ToggleSound(); break;
        }
    }
    private void ReplayCamera(float dt)
    {
        static int Held(Key k) => Input.IsPhysicalKeyPressed(k) ? 1 : 0;
        var pan = new Vector3(Held(Key.D) - Held(Key.A), 0, Held(Key.S) - Held(Key.W));
        if (pan != Vector3.Zero) Field.Pan(pan.Normalized() * dt * 10, 0);
    }
    private void ReplayTick()
    {
        if (Frozen || Finished) return;
        try
        {
            for (int i = 0; i < _speed && !Finished; i++)
            {
                var before = Point(World.Units[LocalSide]);
                _playback!.Step();
                RenderStep(BattleWorld.DeltaSeconds, before);
            }
        }
        catch (Exception e) { StopWatching("录像已停止，" + e.Message); }
    }
    private void BindMatch(BattleWorld world, MatchStart start, int side)
    {
        World = world; LocalSide = side;
        BagEnabled = World.TrainerItemsEnabled; Field.Night = start.Setup.Rules.Night;
        Field.Climate.Bind(World);
        Field.Update(Point(World.Units[0]), Point(World.Units[1]), 0, true);
        _switch = _pivot = null; _controls = new(); ResetItemInput(); _hud.Clear();
        Array.Fill(_waveAges, 2);
        foreach (var wave in _waves) wave.Hide();
        foreach (var orb in _orbs) orb.Visible = false;
        SyncFighters(); Cry(LocalSide);
    }
}
