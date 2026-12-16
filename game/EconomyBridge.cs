using Godot;
using Muyeok.Core;
using GDict = Godot.Collections.Dictionary;
using GArray = Godot.Collections.Array<Godot.Collections.Dictionary>;

public partial class EconomyBridge : Node
{
    [Signal] public delegate void ChangedEventHandler();
    /// <summary>Tests turn this off before the node enters the tree so they never touch the player's save.</summary>
    [Export] public bool UseSave { get; set; } = true;
    private string UserRoot { get; init; } = "user://";
    // Same v4 schema, different leg lengths. Never resume or replace the pre-spacing survey's slot.
    private string SavePath => UserRoot + (_rules.SaveVersion == 3 ? "muyeok_save.json" : "muyeok_save_v4_spacing150.json");
    private string SettingsPath => UserRoot + "muyeok_settings.json";
    private bool _saveBlocked;
    private const double AutosaveSeconds = 10;
    private Balance _rules = null!;
    private Simulation _sim = null!;
    private int _speed = 1;
    private double _sinceSave;
    private bool _pauseOnClose;
    private string _report = "";
    private string _meetResult = "";
    private bool _policyMeet;   // the meeting being reported was settled by the 상행 원칙
    // Keep the four recent general entries, but never evict an earlier road from a multi-road report.
    private readonly LinkedList<string> _notes = new();
    private readonly Queue<LinkedListNode<string>> _recent = new();
    private (int Day, string City, Rumor Story)? _innRumor;

    public override void _Ready()
    {
        var path = ProjectSettings.GlobalizePath("res://");
        OpenWorld(Balance.Load(Path.Combine(path, "..", "balance-data", "p0_economy.json")));
    }

    private void OpenWorld(Balance rules)
    {
        _rules = rules;
        _pauseOnClose = _rules.Offline.PauseOnCloseDefault;
        if (UseSave)
        {
            LoadSettings();
            var slot = ProjectSettings.GlobalizePath(SavePath);
            try
            {
                if (TryLoad(slot)) return;
            }
            catch (Exception error)
            {
                var notice = ProtectFailedSave(slot);
                GD.Print($"{notice} ({error.GetType().Name})");
                StartNew();
                Note(notice); // StartNew clears the ledger, so report the failure afterwards.
                return;
            }
        }
        StartNew();
    }

    private void StartNew()
    {
        _sim = new Simulation(_rules, "kornfeld", (ulong)Time.GetTicksUsec() | 1);
        _innRumor = null;
        _notes.Clear();
        _recent.Clear();
        _sim.Market.Roads.Upgraded += NoteRoad;
        _autoTradeNotice = false;
        Note("코른펠트 시장에서 시작했습니다.");
        foreach (var ev in _sim.DrainEvents()) NoteEvent(ev);
    }

    public void NewGame()
    {
        StartNew();
        _report = "";
        _speed = 1;
        SaveNow();
        EmitSignal(SignalName.Changed);
    }

    // ── save / offline ─────────────────────────────────────────────────────
    private string ProtectFailedSave(string slot)
    {
        // Keep autosave, explicit new game and shutdown from touching an unprotected file.
        _saveBlocked = true;
        var backup = slot + ".bak";
        if (File.Exists(backup)) backup = $"{slot}.{Guid.NewGuid():N}.bak";
        try
        {
            File.Move(slot, backup, overwrite: false);
            _saveBlocked = false;
            return "불러오기 실패: 원본을 .bak 파일로 보관하고 새 게임을 시작했습니다.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "불러오기 실패: 원본 보호를 위해 이번 실행에서는 저장하지 않습니다.";
        }
    }

    private bool TryLoad(string slot)
    {
        string text;
        try { text = File.ReadAllText(slot); }
        catch (FileNotFoundException) { return false; } // Only an absent slot is a normal first run.
        var root = System.Text.Json.Nodes.JsonNode.Parse(text);
        if (root?["sim"]?.GetValue<string>() is not string json ||
            root["saved_at"]?.GetValue<double>() is not double savedAt || !double.IsFinite(savedAt))
            throw new InvalidDataException("Incomplete save envelope");
        if (!Simulation.IsCurrentSave(json, _rules.SaveVersion)) throw new InvalidDataException("Unsupported save version");
        var paused = root["pause_on_close"]?.GetValue<bool>() ?? false;
        _sim = Simulation.Load(_rules, json);
        _sim.Market.Roads.Upgraded += NoteRoad;
        // Clock moved backwards → treat as no time passed (TECH.md 3).
        var elapsed = Math.Max(0, Time.GetUnixTimeFromSystem() - savedAt);
        Note("저장된 게임을 불러왔습니다.");
        foreach (var ev in _sim.DrainEvents()) HandleAutoTradeEvent(ev);
        if (!paused && elapsed >= 1)
        {
            var report = _sim.CatchUp(elapsed / _rules.Time.RealSecondsPerGameDayAuto);
            foreach (var ev in _sim.DrainEvents()) HandleAutoTradeEvent(ev);
            _report = ReportText(report, elapsed);
            Note($"부재중 {report.Days:F1}일이 흘렀습니다.");
        }
        return true;
    }

    private string ReportText(OfflineReport r, double realSeconds)
    {
        var count = (string kind) => r.EventCounts.GetValueOrDefault(kind);
        var hours = realSeconds / 3600;
        var lines = new List<string>
        {
            $"자리를 비운 시간: 현실 {hours:F1}시간 → 게임 {r.Days:F0}일",
            $"소지금: {r.CashBefore:F0} → {r.CashAfter:F0} ({r.CashAfter - r.CashBefore:+0;-0})",
            $"위치: {PlaceName(r.CityBefore)}  ⇒  지금 {PlaceName(r.Place)}",
        };
        var fights = count("fight_won") + count("fight_lost");
        if (count("encounter") > 0)
            lines.Add($"마물 조우 {count("encounter")}번 (싸움 {fights}: 승 {count("fight_won")} · 패 {count("fight_lost")}, 회피 {count("fled")}, " +
                $"포션 쓰고 피함 {count("potion_used")}) · 상행 원칙 '{PolicyName("monster", _sim.Policy.Monster)}'대로 함");
        if (count("monster_avoided") > 0) lines.Add($"상단의 위세에 마물이 {count("monster_avoided")}번 길을 비켰습니다.");
        if (count("forced_food") + count("inn_food") > 0)
            lines.Add($"식량이 떨어져 강제로 산 횟수: 곡물 {count("forced_food")}번, 여관 {count("inn_food")}번");
        if (count("meet") > 0)
            lines.Add($"라이벌 행상과 {count("meet")}번 마주침 (싸움 {count("meet_won") + count("meet_lost")}번: 승 {count("meet_won")} · 패 {count("meet_lost")}, " +
                $"시세를 나눔 {count("meet_shared")}번, 보내 줌 {count("meet_passed") + count("meet_pass")}번) · 상행 원칙 '{PolicyName("rival", _sim.Policy.Rival)}'대로 함");
        if (r.Bankrupt) lines.Add("파산했습니다. 현금 마이너스가 1년 동안 이어졌습니다.");
        lines.AddRange(r.RoadChanges.Select(RoadText));
        return string.Join("\n", lines);
    }

    private string PlaceName(string place) => place.Split('→') is { Length: 2 } p
        ? $"{CityName(p[0])}→{CityName(p[1])} 이동 중" : CityName(place);

    private void SaveNow()
    {
        if (!UseSave || _saveBlocked || _sim is null) return;
        var root = new System.Text.Json.Nodes.JsonObject
        {
            ["saved_at"] = Time.GetUnixTimeFromSystem(),
            ["pause_on_close"] = _pauseOnClose,
            ["sim"] = _sim.Save()
        };
        using var file = Godot.FileAccess.Open(SavePath, Godot.FileAccess.ModeFlags.Write);
        file?.StoreString(root.ToJsonString());
    }

    private void LoadSettings()
    {
        if (!Godot.FileAccess.FileExists(SettingsPath)) return;
        using var file = Godot.FileAccess.Open(SettingsPath, Godot.FileAccess.ModeFlags.Read);
        _pauseOnClose = System.Text.Json.Nodes.JsonNode.Parse(file.GetAsText())?["pause_on_close"]?.GetValue<bool>() ?? _pauseOnClose;
    }

    public void TogglePauseOnClose()
    {
        _pauseOnClose = !_pauseOnClose;
        if (UseSave)
        {
            using var file = Godot.FileAccess.Open(SettingsPath, Godot.FileAccess.ModeFlags.Write);
            file?.StoreString(new System.Text.Json.Nodes.JsonObject { ["pause_on_close"] = _pauseOnClose }.ToJsonString());
        }
        SaveNow();
        EmitSignal(SignalName.Changed);
    }

    public void DismissReport()
    {
        _report = "";
        EmitSignal(SignalName.Changed);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest) SaveNow();
    }

    public override void _ExitTree() => SaveNow();

    public override void _Process(double delta)
    {
        _sinceSave += delta;
        if (_sinceSave >= AutosaveSeconds) { _sinceSave = 0; SaveNow(); }
        if (_speed == 0 || _sim.PendingEncounter is not null) return;
        var traveling = _sim.Destination is not null;
        var previousRoadRevision = _sim.RoadRevision;
        var changed = _sim.AdvanceTime(delta * _speed / _sim.Rules.Time.RealSecondsPerGameDayAuto);
        var events = _sim.DrainEvents();
        if (!changed && events.Count == 0 && _sim.RoadRevision == previousRoadRevision) return;
        if (traveling && _sim.Destination is null) Note($"{CityName(_sim.CityId)} 도착");
        foreach (var e in events) NoteEvent(e);
        if (_sim.PendingEncounter is not null) _speed = 1; // meeting a monster drops the speed to ×1 (TRAVEL.md 2)
        if (_speed > 1 && events.Any(e => e.Kind == "meet")) _speed = 1; // so does meeting a rival caravan (draft)
        if (_sim.Bankrupt) _speed = 0;
        EmitSignal(SignalName.Changed);
    }

#if DEBUG
    public bool DebugRoadTier(string a, string b, int step)
    {
        if (!_sim.DebugRoadTier(a, b, step)) return false;
        EmitSignal(SignalName.Changed);
        return true;
    }
#endif

    /// <summary>UI tests: set cash (e.g. to rebuild the old 300-cash credit scenario).</summary>
    public void DebugCash(double cash) => _sim.DebugSetCash((decimal)cash);

    /// <summary>Debug (F8): force a monster encounter while travelling.</summary>
    public void DebugEncounter(string tier)
    {
        if (!_sim.TriggerEncounter(tier)) return;
        foreach (var e in _sim.DrainEvents()) NoteEvent(e);
        _speed = 1;
        EmitSignal(SignalName.Changed);
    }

    /// <summary>UI tests: set one row of the 상행 원칙.</summary>
    public void DebugPolicy(string row, string value)
    {
        if (_sim.SetPolicy(row, value)) EmitSignal(SignalName.Changed);
    }

    /// <summary>UI tests: carry this many potions of one kind.</summary>
    public void DebugPotions(string id, int count)
    {
        if (_sim.DebugSetPotions(id, count)) EmitSignal(SignalName.Changed);
    }

    /// <summary>UI tests: a party of this many normal horses (sets the caravan's power).</summary>
    public void DebugHorses(int count)
    {
        _sim.DebugHorses(count);
        EmitSignal(SignalName.Changed);
    }

    /// <summary>UI tests: end every national event, so the ordinary food rule applies (the game's events are random).</summary>
    public void DebugCalm()
    {
        foreach (var (realm, ev) in _sim.Market.ActiveEvents.Keys.ToList()) _sim.Market.EndEvent(realm, ev);
        EmitSignal(SignalName.Changed);
    }

    /// <summary>UI tests: other merchants flood the market here with a good, so its price falls.</summary>
    public void DebugGlut(string good, int units)
    {
        if (_sim.Destination is null && _sim.Market.CanSell(_sim.CityId, good)) _sim.Market.AddStock(_sim.CityId, good, units);
        EmitSignal(SignalName.Changed);
    }

    /// <summary>Debug (F10): pretend the game was closed for the given real hours.</summary>
    public void DebugOffline(double hours)
    {
        var report = _sim.CatchUp(hours * 3600 / _rules.Time.RealSecondsPerGameDayAuto);
        _sim.DrainEvents();
        _report = ReportText(report, hours * 3600);
        Note($"(디버그) 부재중 {report.Days:F0}일이 흘렀습니다.");
        EmitSignal(SignalName.Changed);
    }

    public void SetManual(bool on)
    {
        if (_sim.SetManual(on)) Note(on ? "직접 몰기: 같은 시간에 2배 거리를 갑니다." : "자동 이동으로 바꿨습니다.");
        EmitSignal(SignalName.Changed);
    }

    /// <summary>Debug (F7) and UI tests: put the rival's caravan on the player's road, coming the other way.</summary>
    public void DebugRivalAhead(double km)
    {
        if (!_sim.DebugRivalAhead(0, km)) return;
        Note($"(디버그) 라이벌 행상을 {km:F0}km 앞에 세웠습니다.");
        EmitSignal(SignalName.Changed);
    }

    /// <summary>The player's answer to a rival caravan met on the road: rob, info or pass (user decision 2026-12-10).</summary>
    public void ResolveMeet(string choice)
    {
        if (!_sim.ResolveMeet(choice)) return;
        foreach (var e in _sim.DrainEvents()) NoteEvent(e);
        EmitSignal(SignalName.Changed);
    }

    public void DismissMeet()
    {
        _meetResult = "";
        EmitSignal(SignalName.Changed);
    }

    public void ResolveEncounter(bool fight)
    {
        if (!_sim.ResolveEncounter(fight)) return;
        foreach (var e in _sim.DrainEvents()) NoteEvent(e);
        EmitSignal(SignalName.Changed);
    }

    /// <summary>The encounter window's "포션 쓰고 피하기" (user decision 2026-12-10): the cheapest potion that covers it.</summary>
    public void FleeWithPotion()
    {
        if (!_sim.FleeWithPotion()) return;
        foreach (var e in _sim.DrainEvents()) NoteEvent(e);
        EmitSignal(SignalName.Changed);
    }

    /// <summary>The 상행 원칙 window's arrows (user decision 2026-12-10, GROWTH.md 1.1): step one row left (−1) or right (+1).</summary>
    public void CyclePolicy(string row, int step)
    {
        if (_sim.CyclePolicy(row, step) is { } value) Note($"상행 원칙: {RowName(row)} → {PolicyName(row, value)}");
        EmitSignal(SignalName.Changed);
    }

    /// <summary>The general store (user decision 2026-12-10, MONSTERS.md 4): buy one monster-repelling potion.</summary>
    public void BuyPotion(string id)
    {
        var potion = _sim.Rules.Store?.Potions.FirstOrDefault(p => p.Id == id);
        var result = _sim.BuyPotion(id);
        if (result == PurchaseFailure.None && potion is not null)
            Note($"잡화점: {potion.Name} 1개 · {potion.Price:F0} (가진 수 {_sim.PotionCount(id)}개)");
        else if (PurchaseReason(result) is { Length: > 0 } reason)
            Note($"잡화점: {reason}");
        EmitSignal(SignalName.Changed);
    }

    private string RowName(string row) => _sim.Rules.PolicyRules?.Rows.FirstOrDefault(r => r.Id == row)?.Name ?? row;

    private string PolicyName(string row, string value) =>
        _sim.Rules.PolicyRules?.Rows.FirstOrDefault(r => r.Id == row)?.Values.FirstOrDefault(v => v.Id == value)?.Name ?? value;

    private string PotionName(string id) => _sim.Rules.Store?.Potions.FirstOrDefault(p => p.Id == id)?.Name ?? id;

    public void SetSpeed(int speed)
    {
        if (speed is not (0 or 1 or 3 or 5 or 60)) return;
        _speed = speed;
        EmitSignal(SignalName.Changed);
    }

    public void TravelTo(string city, bool directOnly)
    {
        var rerouting = _sim.ActiveJourney is not null;
        var accepted = directOnly ? _sim.BeginDirectTravel(city) : rerouting ? _sim.ChangeDestination(city) : _sim.BeginTravel(city);
        if (!accepted) return;
        if (_sim.ActiveJourney is { } active)
            Note($"{(rerouting ? "목적지 변경" : "출발")}: {Describe(active)}");
        else
            Note($"{CityName(_sim.CityId)} 도착");
        EmitSignal(SignalName.Changed);
    }

    private void NoteEvent(SimEvent e)
    {
        switch (e.Kind)
        {
            case "forced_food": Note($"{CityName(e.City)}: 식량 부족분 곡물 {e.Units}개 강제 구매 · {e.Amount:F2}"); break;
            case "inn_food": Note($"{CityName(e.City)} 여관: 곡물 시장이 없어 식사 {e.Units}끼니 · {e.Amount:F2} (곡물 기준가 ×{_sim.Rules.Supply.InnMultiplier})"); break;
            case "hungry": Note("식량이 떨어졌습니다. 다음 곡물 시장까지 이동속도 -50%"); break;
            case "monster_avoided": Note($"{e.Detail}가 상단의 위세에 눌려 길을 비켰습니다."); break;
            case "encounter": Note($"{e.Detail}와 마주쳤습니다! ({CityName(e.City)} 근처)"); break;
            case "fight_won": Note($"{e.Detail}를 물리쳤습니다. 마물 가죽 {e.Units}개를 얻었습니다."); break;
            case "fight_lost": Note($"{e.Detail}에게 졌습니다. 짐 {e.Units}개를 잃고 하루가 늦어집니다."); break;
            case "fled": Note($"{e.Detail}를 피해 돌아갑니다. {e.Amount:F0}일이 늦어지고 짐 {e.Units}개를 잃었습니다."); break;
            case "potion_used":
            {
                var potion = PotionName(e.Item);
                Note($"{potion}{Josa(potion, "을", "를")} 써서 {e.Detail}{Josa(e.Detail, "을", "를")} 피했습니다. 짐과 날짜는 그대로입니다 (남은 {e.Units}개).");
                break;
            }
            case "auto_trade_unlocked": HandleAutoTradeEvent(e); break;
            case "rival_bankrupt": Note($"{e.Detail}이 파산했습니다."); break;
            case "meet":
                _meetResult = "";
                _policyMeet = false;
                Note($"{CityName(e.City)} 근처에서 {Caravan(e.Detail)}{Josa(Caravan(e.Detail), "과", "와")} 마주쳤습니다!");
                break;
            case "meet_ambush": MeetNote($"{Caravan(e.Detail)}{Josa(Caravan(e.Detail), "이", "가")} 짐을 노리고 덮쳐 왔습니다!"); break;
            case "meet_won":
                MeetNote((e.Amount > 0 ? $"{Caravan(e.Detail)}{Josa(Caravan(e.Detail), "을", "를")} 털었습니다! " : "싸움에서 이겼습니다! ") +
                    (e.Units > 0 ? $"짐 {e.Units}개를 빼앗았습니다." : "실을 자리가 없어 빼앗은 짐은 없습니다.") +
                    (e.Amount > 0 ? "" : " 상대는 하루 늦어집니다."));
                break;
            case "meet_lost":
                MeetNote((e.Amount > 0 ? $"{Caravan(e.Detail)} 털기에 실패했습니다. " : $"{Caravan(e.Detail)}에게 털렸습니다. ") +
                    (e.Units > 0 ? $"짐 {e.Units}개를 빼앗기고 하루가 늦어집니다." : "빼앗긴 짐은 없지만 하루가 늦어집니다."));
                break;
            case "meet_offer": Note($"{Caravan(e.Detail)}{Josa(Caravan(e.Detail), "이", "가")} 서로 본 시세를 나누자고 합니다."); break;
            case "meet_policy":
                // Nobody chose: the 상행 원칙 acts (user decision 2026-12-10); its outcome goes into the meeting window.
                _policyMeet = true;
                MeetNote(e.Item == "attack"
                    ? $"상행 원칙 '{PolicyName("rival", e.Item)}'대로 {Caravan(e.Detail)}{Josa(Caravan(e.Detail), "을", "를")} 털러 갑니다 (이길 확률 {e.Amount:P0})."
                    : e.Units > 0 ? $"상행 원칙 '{PolicyName("rival", e.Item)}'대로 {Caravan(e.Detail)}의 정보 공유 제안을 받아들입니다."
                    : $"상행 원칙 '{PolicyName("rival", e.Item)}'대로 {Caravan(e.Detail)}에게 정보 공유를 제안합니다.");
                break;
            case "meet_shared":
                MeetNote($"{Caravan(e.Detail)}{Josa(Caravan(e.Detail), "과", "와")} 시세를 나눴습니다. 우리가 {e.Units}곳을 새로 알았고, 상대가 {e.Amount:0}곳을 알아 갔습니다 (본 날짜 그대로).");
                break;
            case "meet_refused":
            {
                var text = $"{Caravan(e.Detail)}{Josa(Caravan(e.Detail), "이", "가")} 정보 공유를 거절했습니다.";
                if (_policyMeet) MeetNote(text); else Note(text);
                break;
            }
            case "meet_declined": Note($"{Caravan(e.Detail)}의 정보 공유 제안을 거절했습니다."); break;
            case "meet_news":
                MeetNote(e.Amount > 0 ? $"상대가 본 시세 {e.Units}곳도 빼앗았습니다." : $"우리가 본 시세 {e.Units}곳도 빼앗겼습니다.");
                break;
            case "meet_pass":
            {
                var text = $"{Caravan(e.Detail)}{Josa(Caravan(e.Detail), "을", "를")} 보내 주었습니다.";
                if (_policyMeet) MeetNote(text); else Note(text);
                break;
            }
            case "meet_passed":
                MeetNote($"{Caravan(e.Detail)}{Josa(Caravan(e.Detail), "과", "와")} 그냥 지나쳤습니다 ({PassReason(e.Item)}).");
                break;
            case "victory": Note("라이벌 상단이 모두 무너졌습니다. 승리!"); break;
            case "bankrupt": Note($"파산했습니다. 현금 마이너스가 {_sim.Rules.Finance.BankruptcyNegativeDays}일 이어졌습니다."); break;
        }
    }

    /// <summary>Inn: one drink, one rumour (user decision 2026-12-04).</summary>
    public void HearRumors()
    {
        _innRumor = null;
        var result = _sim.HearRumors();
        switch (result.Failure)
        {
            case RumorFailure.InTransit: Note("이동 중에는 여관에 들를 수 없습니다."); break;
            case RumorFailure.NoCash: Note($"술값 {_sim.Rules.Rumors.Fee:F0}이 없습니다."); break;
            case RumorFailure.Bankrupt: Note("파산했습니다."); break;
            default:
                var rumor = result.Rumors.FirstOrDefault();
                if (rumor is { Kind: "rally" or "tension" })
                {
                    _innRumor = (_sim.Day, _sim.CityId, rumor);
                    break; // Paid war news belongs beside the inn button, never in the journal.
                }
                var said = rumor is null ? "요즘은 별다른 이야기가 없대요." : RumorText(rumor);
                // A road hint already names this town and the other end; keep it to one log line.
                Note(rumor?.Kind == "road" ? $"여관: {said}" :
                    $"{CityName(_sim.CityId)} 여관 (술값 {_sim.Rules.Rumors.Fee:F0}): \"{said}\"");
                break;
        }
        EmitSignal(SignalName.Changed);
    }

    private string? CurrentInnRumor()
    {
        if (_innRumor is not { } heard) return null;
        // Use the inn's actual scope and pair stage, including same-day changes to border roads.
        if (_sim.Rules.WarCycle?.Auto == true && _sim.Destination is null &&
            heard.Day == _sim.Day && heard.City == _sim.CityId && _sim.RumorPool().Contains(heard.Story))
            return RumorText(heard.Story);
        _innRumor = null;
        return null;
    }

    /// <summary>Korean particle by final consonant: (이, 가), (은, 는), (과, 와) ...</summary>
    private static string Josa(string word, string withFinal, string withoutFinal)
    {
        var c = word.Length == 0 ? ' ' : word[^1];
        return c >= 0xAC00 && c <= 0xD7A3 && (c - 0xAC00) % 28 != 0 ? withFinal : withoutFinal;
    }

    private string RumorText(Rumor r)
    {
        string stage(int s) => s switch { 0 => "막 시작됐대요", 2 => "끝나간대요", _ => "한창이래요" };
        switch (r.Kind)
        {
            case "rally":
                return $"{_sim.Rules.Realms[r.Place]}에서 식량이 넉넉해져 병사를 모은대요.";
            case "tension":
            {
                var first = _sim.Rules.Realms[r.Place];
                var other = _sim.Rules.Realms[r.Subject];
                var name = _sim.Rules.PriceModel.Events!.Events["tension"].Name;
                return $"{first}{Josa(first, "과", "와")} {other} 사이에 {name}{Josa(name, "이", "가")} {stage(r.Stage)}.";
            }
            case "road":
                var pair = $"{CityName(_sim.CityId)}–{CityName(r.Place)}";
                return r.Subject switch
                {
                    RoadTier.Dirt => $"{pair}에 흙길이 난대요.",
                    RoadTier.Gravel => $"{pair}에 자갈을 깐대요.",
                    RoadTier.Paved => $"{pair} 길을 포장한대요.",
                    RoadTier.Imperial => $"{pair}에 제국길이 난대요.",
                    _ => throw new InvalidOperationException("Unknown next road tier")
                };
            case "event":
            case "coming":
            {
                var realm = _sim.Rules.Realms.GetValueOrDefault(r.Place, r.Place);
                var name = _sim.Rules.PriceModel.Events!.Events[r.Subject].Name;
                return r.Kind == "coming" ? $"{realm}에서 곧 {name}{Josa(name, "이", "가")} 있을 거래요."
                    : $"{realm}에 {name}{Josa(name, "이", "가")} {stage(r.Stage)}.";
            }
            case "shortage":
                return $"{CityName(r.Place)}{Josa(CityName(r.Place), "은", "는")} 지금 {r.Subject}{Josa(r.Subject, "이", "가")} 품귀 현상을 빚고 있대요.";
            default:
                return $"{CityName(r.Place)}{Josa(CityName(r.Place), "은", "는")} 지금 {r.Subject} 가격이 폭락했대요.";
        }
    }

    public void Purchase(string kind, string id)
    {
        var offer = _sim.Offers().FirstOrDefault(o => o.Kind == kind && o.Id == id);
        var result = _sim.Purchase(kind, id);
        if (result == PurchaseFailure.None && offer is not null) Note($"{offer.Label} · {offer.Price:F0}");
        foreach (var ev in _sim.DrainEvents()) NoteEvent(ev);
        EmitSignal(SignalName.Changed);
    }

    public string PurchaseBatch(string kind, string id, int amount, bool matchTarget)
    {
        if (amount < 0) return "수량은 0 이상이어야 합니다.";
        var offer = _sim.Offers().FirstOrDefault(o => o.Kind == kind && o.Id == id);
        var (bought, failure) = _sim.PurchaseBatch(kind, id, amount, matchTarget);
        var unit = kind == "wagon" ? "대" : "마리";
        var reason = PurchaseReason(failure);
        var result = $"{bought}{unit} 구매 · 보유 {_sim.OwnedTransport(kind, id)}{unit}";
        if (reason.Length > 0) result += $" — {reason}";
        if (bought > 0 && offer is not null) Note($"{offer.Label} · {result} · {bought * offer.Price:F0}원");
        foreach (var ev in _sim.DrainEvents()) NoteEvent(ev);
        EmitSignal(SignalName.Changed);
        return result;
    }

    private string PurchaseReason(PurchaseFailure f) => f switch
    {
        PurchaseFailure.InTransit => "이동 중에는 살 수 없습니다.",
        PurchaseFailure.NegativeCash => "마이너스(대출) 상태에서는 교역만 할 수 있습니다.",
        PurchaseFailure.NoCash => "사고 나면 소지금이 마이너스가 됩니다.",
        PurchaseFailure.NoHorses => $"마차 1대당 말 {_sim.Rules.Transport.Wagon.HorsesPerWagon}마리가 필요합니다.",
        PurchaseFailure.HerdLimit => $"더 데려가면 이동속도가 1% 아래로 떨어집니다. 지금 최대 {_sim.MaxAnimals}마리입니다(교역 레벨이 오르면 늘어납니다).",
        PurchaseFailure.SoldOut => "재고가 없습니다. 다른 상단이 사 갔거나 아직 들어오지 않았습니다.",
        PurchaseFailure.Bankrupt => "파산했습니다.",
        PurchaseFailure.NoFacility => "판매 시설이 없습니다.",
        _ => ""
    };

    public void ExecuteTrade(string good, bool buy, int units)
    {
        var quote = _sim.Trade(good, buy, units);
        if (quote.Allowed) Note($"{_sim.Rules.Goods[good].Name} {quote.Units}개 {(buy ? "구매" : "판매")} · {quote.Total:F2} (평균 {quote.Average:F2})");
        EmitSignal(SignalName.Changed);
    }

    /// <summary>"손해를 보고 팔까요?" answered yes (user decision 2026-12-10: in the market food may be sold at a loss too):
    /// sell below what the goods cost.</summary>
    public void ExecuteLossSale(string good, int units)
    {
        var q = _sim.Trade(good, false, units, allowLoss: true);
        if (q.Allowed)
            Note($"{_sim.Rules.Goods[good].Name} {q.Units}개 손해를 보고 판매 · {q.Total:F2} (평균 {q.Average:F2}) · 산 값 {q.Cost:F2}, 손해 {q.Cost - q.Total:F2}");
        EmitSignal(SignalName.Changed);
    }

    /// <summary>A trade button's preview. Food that would sell below its cost (refused by the ordinary rule) is offered as a
    /// sale at a loss: <c>loss</c> = true, the numbers of that sale, and the market asks once before selling (draft).</summary>
    public GDict Preview(string good, bool buy, int units)
    {
        var q = _sim.Quote(good, buy, units);
        var d = new GDict { ["allowed"] = q.Allowed, ["units"] = q.Units, ["total"] = $"{q.Total:F2}",
            ["average"] = $"{q.Average:F2}", ["reason"] = TradeReason(q.Failure), ["loss"] = false };
        if (!buy && q.Failure == TradeFailure.Loss)
        {
            var a = _sim.Quote(good, false, units, allowLoss: true);
            if (a.Allowed)
            {
                d["allowed"] = true; d["loss"] = true; d["units"] = a.Units; d["total"] = $"{a.Total:F2}"; d["average"] = $"{a.Average:F2}";
                d["cost"] = $"{a.Cost:F2}"; d["cost_average"] = $"{a.Cost / a.Units:F2}"; d["loss_amount"] = $"{a.Cost - a.Total:F2}";
                d["reason"] = "산 값보다 싸게 팔게 됩니다. 누르면 \"손해를 보고 팔까요?\"를 한 번 묻습니다.";
            }
            else d["reason"] = TradeReason(a.Failure);
        }
        return d;
    }

    private static string TradeReason(TradeFailure failure) => failure switch
    {
        TradeFailure.InTransit => "이동 중에는 거래할 수 없습니다.",
        TradeFailure.NoListing => "이 도시에서 거래하지 않는 품목입니다.",
        TradeFailure.NotSold => "이 도시는 이 품목을 만들지 않아 팔지 않습니다. 들어오는 즉시 도시에서 씁니다.",
        TradeFailure.NoStock => "시장 재고가 부족합니다.",
        TradeFailure.NoSpace => "적재 공간이 부족합니다.",
        TradeFailure.NoCash => "소지금이 부족합니다.",
        TradeFailure.Bankrupt => "파산했습니다.",
        TradeFailure.NoCargo => "판매 가능한 보유량이 부족합니다.",
        TradeFailure.Expired => "유통기한이 지난 짐은 팔 수 없습니다.",
        TradeFailure.Loss => "매입 도시가 아닌 곳에서는 식료품을 손해 보고 팔 수 없습니다.",
        _ => ""
    };

    public GDict Snapshot()
    {
        var rules = _sim.Rules;
        var local = _sim.Destination is null;
        var goods = new GArray();
        foreach (var (id, good) in rules.Goods)
        {
            var listing = local && _sim.Market.HasListing(_sim.CityId, id);
            var sellOnly = local && _sim.Market.IsSellOnly(_sim.CityId, id);
            var buyable = local && _sim.Market.CanBuy(_sim.CityId, id);
            var m = _sim.Market;
            var quantity = _sim.Quantity(id);
            var expires = _sim.DaysLeft(id);
            var expired = _sim.ExpiredCount(id);
            var expiry = expires is int d ? $"{d}일" : "—";
            if (expired > 0) expiry = _sim.FreshDaysLeft(id) is int fresh ? $"{fresh}일 / 만료 {expired}" : $"만료 {expired}개";
            goods.Add(new GDict { ["id"] = id, ["name"] = good.Name, ["listed"] = listing, ["class"] = rules.Population.GroupOf(id) is { } grp ? rules.Population.NeedGroups[grp].Name : $"{good.Category} · {good.Class}",
                ["stock"] = buyable ? $"{m.BuyStock(_sim.CityId, id):F0}" : "—",
                ["price"] = !local ? "—"
                    : buyable && m.Accepts(_sim.CityId, id) ? $"살 {m.BuyPrice(_sim.CityId, id):F2} · 팔 {m.SellPrice(_sim.CityId, id):F2}"
                    : buyable ? $"살 {m.BuyPrice(_sim.CityId, id):F2} · 팔 {m.SellPrice(_sim.CityId, id):F2}"
                    : listing ? $"팔 {m.SellPrice(_sim.CityId, id):F2}"
                    : sellOnly ? $"팔 {m.SellPrice(_sim.CityId, id):F2} (요구 없음)" : "—",
                ["sell_only"] = sellOnly, ["buyable"] = buyable,
                ["quantity"] = quantity, ["cost"] = quantity > 0 ? $"{_sim.AverageCost(id):F2}" : "—",
                ["expiry"] = expiry });
        }
        var routes = new GArray();
        if (local)
            foreach (var route in _sim.DirectRoutes())
                routes.Add(new GDict { ["id"] = route.B, ["name"] = CityName(route.B), ["days"] = DaysFor(_sim.EstimateDays(route)),
                    ["km"] = route.Km, ["tier"] = route.Tier });
        var memory = new GArray();
        var previews = new GDict();
        foreach (var (id, city) in rules.Cities)
        {
            var preview = RoutePreview(id);
            if (preview.Length > 0) previews[id] = preview;
            memory.Add(_sim.LastSeen.TryGetValue(id, out var last)
                ? new GDict { ["id"] = id, ["city"] = city.Name, ["age"] = $"마지막으로 본 값 ({_sim.Day - last.Day}일 전)",
                    ["prices"] = string.Join(" · ", last.Prices.Select(p => $"{rules.Goods[p.Key].Name} {p.Value:F2}")) }
                : new GDict { ["id"] = id, ["city"] = city.Name, ["age"] = "미방문", ["prices"] = "—" });
        }
        var roads = new GArray();
        foreach (var route in _sim.WorldRoutes)
            roads.Add(new GDict { ["a"] = route.A, ["b"] = route.B, ["days"] = DaysFor(_sim.EstimateDays(route)),
                ["km"] = route.Km, ["tier"] = route.Tier });
        var active = _sim.ActiveJourney;
        var legs = new GArray();
        if (active is not null)
            foreach (var leg in active.Legs)
                legs.Add(new GDict { ["a"] = leg.A, ["b"] = leg.B, ["days"] = DaysFor(_sim.EstimateDays(leg)),
                    ["km"] = leg.Km, ["start"] = leg.StartFraction, ["tier"] = leg.Road.Tier });
        var monthDays = rules.Time.GameDaysPerMonth;
        var monthIndex = _sim.Day / monthDays;
        var snapshot = new GDict { ["city_id"] = _sim.CityId, ["place"] = local ? CityName(_sim.CityId) : $"{CityName(_sim.CityId)} → {CityName(_sim.Destination!)} 이동 중 · { _sim.TravelDaysLeft}일 남음",
            ["day"] = _sim.Day, ["date"] = $"{monthIndex / 12 + 1}년 {monthIndex % 12 + 1}월 {_sim.Day % monthDays + 1}일",
            ["cash"] = (double)_sim.Cash, ["cash_text"] = $"{_sim.Cash:F2}", ["cargo"] = _sim.CargoCount,
            ["capacity"] = _sim.Capacity, ["speed"] = _speed, ["traveling"] = !local,
            ["goods"] = goods, ["routes"] = routes, ["memory"] = memory, ["roads"] = roads, ["road_revision"] = _sim.RoadRevision,
            ["destination"] = _sim.Destination ?? "", ["travel_days_left"] = _sim.TravelDaysLeft,
            ["previews"] = previews, ["journey_legs"] = legs, ["journey_text"] = active is null ? "" : Describe(active),
            ["remaining_text"] = active is not null && active.Legs[0].StartOffset > 0
                ? $"{_sim.TravelDaysLeft}" : $"{_sim.TravelDaysLeft}",
            ["leg_index"] = _sim.LegIndex, ["leg_days_elapsed"] = (int)Math.Floor(_sim.LegKmElapsed / _rules.Travel.BaseKmPerDay),
            ["leg_progress"] = active is null || active.Legs[_sim.LegIndex].Km <= 0 ? 0 : _sim.LegKmElapsed / active.Legs[_sim.LegIndex].Km,
            ["log"] = string.Join("\n", _notes), ["party"] = PartyText(), ["finance"] = FinanceText(),
            ["auto_unlocked"] = _sim.AutoTradeUnlocked, ["auto_running"] = _sim.AutoTradeRunning, ["auto_notice"] = _autoTradeNotice,
            ["finance_alert"] = _sim.Cash < 0 || _sim.Hungry || _sim.Bankrupt, ["offers"] = OffersArray(local),
            ["manual"] = _sim.Manual, ["encounter"] = EncounterDict(), ["buff"] = BuffText(), ["report"] = _report,
            ["pause_on_close"] = _pauseOnClose, ["city_tag"] = local ? CityInfo(_sim.CityId) : "", ["rumor_fee"] = $"{_sim.Rules.Rumors.Fee:F0}", ["rivals"] = RivalText(), ["stall_days"] = _sim.StallDays,
            ["meet"] = MeetDict(), ["meet_result"] = _meetResult,
            ["policy"] = PolicyArray(), ["policy_text"] = PolicyText(), ["potions"] = PotionArray(), ["potions_text"] = PotionText() };
        if (CurrentInnRumor() is { } line) snapshot["inn_rumor"] = line;
        return snapshot;
    }

    /// <summary>The 상행 원칙 window's rows (user decision 2026-12-10): name, current value and its place among the values.</summary>
    private GArray PolicyArray()
    {
        var rows = new GArray();
        foreach (var r in _sim.Rules.PolicyRules?.Rows ?? Array.Empty<PolicyRow>())
        {
            var value = _sim.PolicyValue(r.Id);
            rows.Add(new GDict { ["id"] = r.Id, ["name"] = r.Name, ["value"] = value, ["value_name"] = PolicyName(r.Id, value),
                ["index"] = Array.FindIndex(r.Values, v => v.Id == value), ["count"] = r.Values.Length });
        }
        return rows;
    }

    private string PolicyText() =>
        string.Join(" · ", (_sim.Rules.PolicyRules?.Rows ?? Array.Empty<PolicyRow>()).Select(r => PolicyName(r.Id, _sim.PolicyValue(r.Id))));

    /// <summary>The general store's shelf (user decision 2026-12-10, MONSTERS.md 4): name, price, how many are carried.</summary>
    private GArray PotionArray()
    {
        var list = new GArray();
        var offers = _sim.PotionOffers();
        foreach (var p in _sim.Rules.Store?.Potions ?? Array.Empty<Potion>())
        {
            var offer = offers.FirstOrDefault(o => o.Id == p.Id);
            list.Add(new GDict { ["id"] = p.Id, ["name"] = p.Name, ["short"] = p.Short, ["price"] = $"{p.Price:F0}",
                ["owned"] = _sim.PotionCount(p.Id),
                ["covers"] = string.Join(" · ", p.Covers.Select(t => _sim.Rules.Encounters.Tiers.TryGetValue(t, out var tier) ? tier.Name : t)),
                ["allowed"] = offer?.Allowed ?? false, ["reason"] = offer is null ? "" : PurchaseReason(offer.Failure) });
        }
        return list;
    }

    /// <summary>The potions carried, short for the top line: "포션 소0·중1·대0" (the first letter of each potion's short name).</summary>
    private string PotionText() => _sim.Rules.Store is { } store
        ? "포션 " + string.Join("·", store.Potions.Select(p => $"{(p.Short.Length > 0 ? p.Short[..1] : p.Id)}{_sim.PotionCount(p.Id)}")) : "";

    /// <summary>Why a rival caravan was let pass without a choice: the 상행 원칙 value (user decision 2026-12-10).</summary>
    private string PassReason(string policy) => policy switch
    {
        "" => "고르지 않아 보내 줌",
        "attack" => $"고르지 않아 상행 원칙 '{PolicyName("rival", policy)}'대로 했지만 이길 확률이 {(_sim.Rules.PolicyRules?.FightMinWin ?? 0.5):P0} 미만이라 보내 줌",
        _ => $"고르지 않아 상행 원칙 '{PolicyName("rival", policy)}'대로 보내 줌",
    };

    private string CityName(string id) => _sim.Rules.Cities.TryGetValue(id, out var c) ? c.Name : id;

    /// <summary>Population and requested-goods fulfillment (shown for playtesting; growth itself comes in P2).</summary>
    private string CityInfo(string id)
    {
        var city = _sim.Rules.Cities[id];
        var needs = string.Join(" ", _sim.Market.Needs(id).Select(n => $"{_sim.Rules.Population.NeedGroups[n].Name} {_sim.Market.NeedFulfillment(id, n):P0}"));
        var info = $"인구 {_sim.Market.Population(id):N0} · 충족률 {_sim.Market.Fulfillment(id):P0} ({needs})";
        // The right end of the tag can be ellipsized. Keep the event beside the city name.
        if (_sim.Rules.WarCycle?.Auto == true && _sim.Market.ActiveEvents.ContainsKey((city.Realm, "tension")))
            info = $"[{_sim.Rules.PriceModel.Events!.Events["tension"].Name}]  {info}";
        var tag = CityTag(id);
        return tag.Length > 0 ? $"{info}  ·  {tag}" : info;
    }

    /// <summary>Rival companies at a glance (P2): size and where they are; worth is only rough.</summary>
    private string RivalText()
    {
        if (_sim.Rivals.Count == 0) return "";
        var parts = _sim.Rivals.Select(r => r.Bankrupt ? $"{r.Name}: 파산"
            : $"{r.Name}: 말 {r.Sim.Animals} · 마차 {r.Sim.Wagons} · 자산 약 {Math.Round(r.Worth / 1000m) * 1000m:N0} · " +
              (r.Sim.Destination is { } d ? $"{CityName(r.Sim.CityId)} → {CityName(d)}" : CityName(r.Sim.CityId)));
        return (_sim.Victory ? "승리! 라이벌 상단이 모두 무너졌습니다.  |  " : "라이벌  |  ") + string.Join("   ", parts);
    }

    /// <summary>The rivals' books for the ledger window (user decision 2026-12-10: what a rival does must leave a record).
    /// Each finished year in one line, the running year, then the latest lines, newest first.</summary>
    public string RivalBook()
    {
        if (_sim.Rivals.Count == 0) return "라이벌 상단이 없습니다.";
        var lines = new List<string>();
        foreach (var r in _sim.Rivals)
        {
            var b = r.Books;
            lines.Add($"{r.Name}{(r.Bankrupt ? " (파산)" : "")}  —  현금 {r.Sim.Cash:N0} · 말 {r.Sim.Animals} · 마차 {r.Sim.Wagons} · 자산 약 {Math.Round(r.Worth / 1000m) * 1000m:N0}");
            foreach (var y in b.Years.TakeLast(4))
                lines.Add(YearLine(y, $"{y.Year + 1}년", y.Net));
            lines.Add(YearLine(b.Current, $"{b.Current.Year + 1}년(진행 중)", r.Sim.Cash - b.YearStartCash));
            lines.Add("최근 기록 (새것부터)");
            foreach (var e in b.Entries.Reverse().Take(18)) lines.Add("  " + EntryLine(e));
            lines.Add("");
        }
        return string.Join("\n", lines).TrimEnd();
    }

    private static string YearLine(LedgerYear y, string label, decimal net) =>
        $"{label}: 여정 {y.Trips}번 · 매출 {y.Sales:N0} · 매입 {y.Purchases:N0} · 말·마차 {y.Caravan:N0} · 식량·유지비·이자 {y.Costs:N0} · 현금 증감 {net:+#,0;-#,0;0}";

    private string EntryLine(LedgerEntry e)
    {
        var date = DateText(e.Day);
        var city = CityName(e.City);
        var good = _sim.Rules.Goods.TryGetValue(e.Subject, out var g) ? g.Name : e.Subject;
        var breed = _sim.Rules.Transport.Breeds.TryGetValue(e.Subject, out var br) ? br.Name : e.Subject;
        return e.Kind switch
        {
            "buy" => $"{date} {city}: {good} {e.Units}개 매입 {e.Amount:N0}",
            "sell" => $"{date} {city}: {good} {e.Units}개 매출 +{e.Amount:N0}",
            "horse" => $"{date} {city}: {breed} 1마리 구입 {e.Amount:N0}",
            "wagon" => $"{date} {city}: 마차 1대 구입 {e.Amount:N0}",
            "depart" => $"{date} {city} 출발 → {CityName(e.Subject)} (약 {e.Units}일)",
            "trip" => $"{date} {city} 도착 ({CityName(e.Subject)}에서 {e.Units}일): 여정 손익 {e.Amount:+#,0;-#,0;0}",
            "forced_food" => $"{date} {city}: 굶주려서 {good} {e.Units}개를 값 상관없이 삼 {e.Amount:N0}",
            "inn_food" => $"{date} {city}: 굶주려서 여관에서 {e.Units}끼 먹음 {e.Amount:N0}",
            "upkeep" => $"{date}: 이달 유지비 {e.Amount:N0}",
            "interest" => $"{date}: 이달 빚 이자 {e.Amount:N0}",
            "rumor" => $"{date} {city}: 여관 소문 {e.Amount:N0}",
            "fight_won" => $"{date} {city} 근처: {e.Subject}와 싸워 이김 (전리품 {e.Units}개)",
            "fight_lost" => $"{date} {city} 근처: {e.Subject}에게 져서 짐 {e.Units}개를 잃음",
            "fled" => $"{date} {city} 근처: {e.Subject}를 피해 달아남 (짐 {e.Units}개를 잃음)",
            "bankrupt" => $"{date}: 파산",
            "meet" => $"{date} {city} 근처: 플레이어 상단과 마주침 → " + e.Subject switch
                { "rob" => "털기로 함", "share" => "정보 공유를 제안함", _ => "그냥 보내 주기로 함" },
            "shared" => $"{date} {city} 근처: 플레이어 상단과 시세를 나눔 (새로 안 곳 {e.Units}곳)",
            "refused" => $"{date} {city} 근처: 플레이어 상단의 정보 공유 제안을 거절함",
            "declined" => $"{date} {city} 근처: 플레이어 상단이 정보 공유 제안을 거절함",
            "news_won" => $"{date} {city} 근처: 싸움에 이겨 플레이어 상단의 시세 {e.Units}곳도 빼앗음",
            "news_lost" => $"{date} {city} 근처: 싸움에 져서 시세 {e.Units}곳도 빼앗김",
            "rob_won" => e.Subject == "rival" ? $"{date} {city} 근처: 플레이어 상단을 털어 짐 {e.Units}개를 빼앗음"
                : $"{date} {city} 근처: 플레이어 상단이 덮쳤지만 이겨서 짐 {e.Units}개를 빼앗음",
            "rob_lost" => e.Subject == "rival" ? $"{date} {city} 근처: 플레이어 상단을 털려다 져서 짐 {e.Units}개를 빼앗김 (하루 늦어짐)"
                : $"{date} {city} 근처: 플레이어 상단에게 털려 짐 {e.Units}개를 빼앗김 (하루 늦어짐)",
            "debug" => $"{date}: (시험용) 현금 조정 {e.Amount:+#,0;-#,0;0}",
            _ => $"{date} {city}: {e.Kind} {e.Subject} {e.Units} {e.Amount:N0}",
        };
    }

    private string DateText(int day)
    {
        var monthDays = _sim.Rules.Time.GameDaysPerMonth;
        var monthIndex = day / monthDays;
        return $"{monthIndex / 12 + 1}년 {monthIndex % 12 + 1}월 {day % monthDays + 1}일";
    }

    private string CityTag(string id)
    {
        var city = _sim.Rules.Cities[id];
        var parts = new List<string>();
        if (city.Foreign) parts.Add($"해외 · {city.Language} · 관세 {_sim.Rules.ForeignTrade.Tariff:P0}");
        // Visiting shows what is happening in this country (user decision 2026-12-04: events are learned at the inn or on the spot).
        foreach (var ((realm, ev), _) in _sim.Market.ActiveEvents.Where(e => e.Key.Realm == city.Realm))
            if (ev != "tension") parts.Add($"{_sim.Rules.PriceModel.Events!.Events[ev].Name} 중");
        return string.Join(" · ", parts);
    }

    // Shown top-left. Deliberately says only "fast in the desert"; the number stops at +50% (user decision 2026-12-04).
    private string BuffText() => _sim.Camels > 0 ? $"사막 이동 +{_sim.DesertBonus * 100:0}%" : "";

    private static string Caravan(string company) => $"{company} 행상";

    /// <summary>A meeting's outcome: into the log and into the meeting window until the player closes it.</summary>
    private void MeetNote(string text)
    {
        Note(text);
        _meetResult = _meetResult.Length == 0 ? text : $"{_meetResult}\n{text}";
    }

    /// <summary>The meeting window (user decision 2026-12-10): who it is, what can be seen of it, the three choices.</summary>
    private GDict MeetDict()
    {
        if (_sim.PendingMeet is not { } m) return new GDict();
        var who = Caravan(m.Name);
        var lines = new List<string>
        {
            $"{CityName(m.Near)} 근처에서 {who}{Josa(who, "과", "와")} 마주쳤습니다.",
            $"상대: 말 {m.TheirAnimals}마리 · 마차 {m.TheirWagons}대 · 짐 {m.TheirCargo}개    |    내 빈자리 {m.MyRoom}개",
            $"전력 {m.MyPower:0} 대 {m.TheirPower:0}",
        };
        var choices = new GArray();
        GDict Choice(string id, string text) => new() { ["id"] = id, ["text"] = text };
        if (m.Stage == "refused")
        {
            lines.Add("상대가 정보 공유를 거절했습니다.");
            lines.Add("싸워서 빼앗기: 이기면 상대가 본 시세와 짐(실을 수 있는 만큼)을 빼앗고,\n         지면 우리 시세와 짐을 빼앗기고 하루 늦어집니다.");
            choices.Add(Choice("fight", $"싸워서 빼앗기  ·  이길 확률 {m.WinChance:P0}"));
            choices.Add(Choice("pass", "보내주기"));
        }
        else
        {
            if (m.RivalChoice == "share") lines.Add("상대가 서로 본 시세를 나누자고 합니다.");
            lines.Add("털기: 이기면 상대 짐을 실을 수 있는 만큼 빼앗고,\n         지면 내 짐을 빼앗기고 하루 늦어집니다.");
            lines.Add(m.RivalChoice == "share" ? "정보 공유: 서로 본 도시 시세를 본 날짜와 함께 나눕니다."
                : "정보 공유: 서로 본 시세를 나누자고 합니다. 상대가 거절하면 싸워서 빼앗을 수 있습니다(이때는 짐도).");
            choices.Add(Choice("rob", $"털기  ·  이길 확률 {m.WinChance:P0}"));
            choices.Add(Choice("share", m.RivalChoice == "share" ? "정보 공유 (받아들이기)" : "정보 공유 제안"));
            choices.Add(Choice("pass", m.RivalChoice == "share" ? "보내주기 (거절)" : "보내주기"));
        }
        return new GDict { ["name"] = m.Name, ["text"] = string.Join("\n", lines), ["choices"] = choices, ["left"] = MeetLeft() };
    }

    /// <summary>How long until the two caravans are out of reach (then the rival is let pass), in real seconds.</summary>
    public string MeetLeft()
    {
        if (_sim.PendingMeet is null) return "";
        var days = _sim.MeetDaysLeft;
        var rule = $"상행 원칙 '{PolicyName("rival", _sim.Policy.Rival)}'대로 합니다";
        if (double.IsInfinity(days)) return $"같은 길을 나란히 가는 중 · 고르지 않으면 멀어질 때 {rule}";
        if (_speed == 0) return $"일시정지 중 · 고르지 않고 지나치면 {rule}";
        return $"고르지 않으면 약 {Math.Ceiling(days * _rules.Time.RealSecondsPerGameDayAuto / _speed):0}초 뒤 지나치며 {rule}";
    }

    /// <summary>Manual start for tests/debug. Map clicks never call this.</summary>
    public bool DebugStartTension(string a, string b)
    {
        if (!_sim.Market.TryStartTension(a, b)) return false;
        EmitSignal(SignalName.Changed);
        return true;
    }

    public string WarPhaseBetween(string a, string b) => _sim.Market.PhaseBetween(a, b).ToString();

    /// <summary>Read on selection and state changes, not on each camera frame.</summary>
    public GDict MapRelations(string realm) => new()
    {
        ["name"] = _rules.Realms.GetValueOrDefault(realm, realm),
        ["enemies"] = _sim.Market.EnemiesOf(realm),
        ["allies"] = _sim.Market.AlliesOf(realm)
    };

    /// <summary>The 3D map's fixed layout (user decision 2026-12-10): city positions in km and the roads' bends.</summary>
    public GDict MapData()
    {
        var cities = new GArray();
        var roads = new GArray();
        if (_rules.Map is not { } map) return new GDict { ["cities"] = cities, ["roads"] = roads };
        foreach (var (id, city) in _rules.Cities)
            if (map.Cities.TryGetValue(id, out var p))
                cities.Add(new GDict { ["id"] = id, ["name"] = city.Name, ["x"] = p[0], ["z"] = p[1], ["capital"] = city.Capital,
                    ["realm"] = city.Realm, ["color"] = map.RealmColors.GetValueOrDefault(city.Realm, "#24392f") });
        for (var i = 0; i < _sim.WorldRoutes.Count; i++)
        {
            var route = _sim.WorldRoutes[i];
            var points = new Godot.Collections.Array { new Vector2((float)map.Cities[route.A][0], (float)map.Cities[route.A][1]) };
            var bends = _rules.TravelRoutes[i].Offroad ? map.OffroadBends : map.Roads;
            foreach (var bend in bends?.GetValueOrDefault($"{route.A}|{route.B}") ?? Array.Empty<double[]>())
                points.Add(new Vector2((float)bend[0], (float)bend[1]));
            points.Add(new Vector2((float)map.Cities[route.B][0], (float)map.Cities[route.B][1]));
            var kind = _rules.IsDesert(route.A, route.B) ? "desert" : _rules.IsMountain(route.A, route.B) ? "mountain" : "normal";
            roads.Add(new GDict { ["a"] = route.A, ["b"] = route.B, ["km"] = route.Km, ["kind"] = kind,
                ["tier"] = route.Tier, ["points"] = points });
        }
        return new GDict { ["cities"] = cities, ["roads"] = roads, ["road_revision"] = _sim.RoadRevision };
    }

    /// <summary>Where every caravan is right now (read by the map each frame): on a road (a, b, km from a) or in a city.</summary>
    public GDict MapState()
    {
        var rivals = new GArray();
        foreach (var r in _sim.Rivals)
            rivals.Add(SpotDict(r.Sim, new GDict { ["id"] = r.Id, ["name"] = r.Name, ["animals"] = r.Sim.Animals,
                ["bankrupt"] = r.Bankrupt, ["meeting"] = _sim.PendingMeet?.RivalId == r.Id }));
        var legs = new GArray();
        if (_sim.ActiveJourney is { } active)
            foreach (var leg in active.Legs)
                legs.Add(new GDict { ["a"] = leg.A, ["b"] = leg.B, ["start"] = leg.StartOffset, ["road_km"] = leg.Road.Km });
        return new GDict { ["me"] = SpotDict(_sim, new GDict { ["animals"] = _sim.Animals }), ["rivals"] = rivals, ["legs"] = legs,
            ["leg_index"] = _sim.LegIndex, ["road_revision"] = _sim.RoadRevision };
    }

    private static GDict SpotDict(Simulation s, GDict d)
    {
        if (s.Spot is { } p)
        {
            d["a"] = p.A; d["b"] = p.B; d["km"] = p.Km; d["road_km"] = p.RoadKm;
        }
        else d["city"] = s.CityId;
        return d;
    }

    private GDict EncounterDict()
    {
        if (_sim.PendingEncounter is not { } e) return new GDict();
        var tier = _sim.Rules.Encounters.Tiers[e.Tier];
        return new GDict { ["name"] = e.Name, ["win"] = $"{e.WinChance:P0}", ["near"] = CityName(e.NearCity),
            ["power"] = $"{_sim.Power:0} 대 {e.EnemyPower:0}",
            ["fight"] = $"싸운다 · 승률 {e.WinChance:P0} (이기면 마물 가죽 {tier.Loot}개, 지면 짐 {tier.LoseCargo:P0}와 하루)",
            ["flee"] = $"피한다 · {tier.FleeDays}일 지연, 짐 {tier.FleeCargo:P0} 손실",
            // Only when a potion covers this monster (user decision 2026-12-10, MONSTERS.md 4): the cheapest one is spent.
            ["potion"] = _sim.CoveringPotion(e.Tier) is { } potion
                ? $"포션 쓰고 피하기 ({potion.Short} · 남은 {_sim.PotionCount(potion.Id)}개) · 짐·날짜를 잃지 않음" : "" };
    }

    private string PartyText()
    {
        var t = _sim.Rules.Transport;
        var horses = string.Join(", ", _sim.Horses.GroupBy(h => h).Select(g => $"{t.Breeds[g.Key].Name} {g.Count()}"));
        var hunger = _sim.Hungry ? $"  ·  굶주림(이동 -50%, 부족 {_sim.HungerDebt})" : "";
        var size = _sim.Animals > _sim.FreeAnimals ? $" · 크기 감속 ×{_sim.SizeMult:0.00}" : "";
        return $"일행: 사람 {_sim.People} · 말 {_sim.Horses.Count}/{_sim.FreeAnimals}({horses}){size} · 마차 {_sim.Wagons}대 · 교역 Lv {_sim.TotalTradeLevel}  |  " +
               $"식량 {_sim.FoodCarried}개 (월 {_sim.FoodPerMonth}개 소비){hunger}";
    }

    private string FinanceText()
    {
        if (_sim.Bankrupt) return "파산";
        var upkeep = $"월 유지비 {_sim.UpkeepPerMonth:F0}";
        if (_sim.Cash >= 0 && _sim.NegativeDays == 0) return upkeep;
        var limit = _sim.Rules.Finance.BankruptcyNegativeDays;
        return $"{upkeep}  |  대출 이자 월 {_sim.MonthlyInterestRate:P0} · 마이너스 {_sim.NegativeDays}/{limit}일";
    }

    private GArray OffersArray(bool local)
    {
        var list = new GArray();
        if (!local) return list;
        foreach (var o in _sim.Offers())
            list.Add(new GDict { ["kind"] = o.Kind, ["id"] = o.Id, ["label"] = $"{o.Label} · {o.Price:F0}",
                ["owned"] = _sim.OwnedTransport(o.Kind, o.Id),
                ["allowed"] = o.Allowed, ["reason"] = PurchaseReason(o.Failure) });
        return list;
    }

    private static int DaysFor(double days) => (int)Math.Ceiling(days - 1e-9);
    private static string KmText(double km, double days) => $"{km:0.#}km · 약 {DaysFor(days)}일";

    public string RoutePreview(string city)
    {
        if (_sim.ActiveJourney is { } active)
        {
            if (city == active.Destination)
            {
                var remaining = active.Legs.Skip(_sim.LegIndex).Select(leg => CityName(leg.B)).Prepend("현재 위치");
                return $"{string.Join(" → ", remaining)} · {KmText(_sim.RemainingKm, _sim.RemainingTravelDays)}";
            }
            return _sim.PreviewReroute(city) is { } plan ? Describe(plan, true) : "";
        }
        return _sim.FindRoute(city) is { } route
            ? $"{string.Join(" → ", route.Legs.Select(leg => CityName(leg.B)).Prepend(CityName(_sim.CityId)))} · {KmText(route.TotalKm, _sim.EstimateDays(route))}"
            : "";
    }

    private string Describe(TravelPlan plan, bool fromRoad = false)
    {
        var start = fromRoad || plan.Legs[0].StartOffset > 0 ? "현재 위치" : CityName(plan.Legs[0].A);
        return $"{string.Join(" → ", plan.Legs.Select(leg => CityName(leg.B)).Prepend(start))} · {KmText(plan.TotalKm, _sim.EstimateDays(plan))}";
    }
    private string RoadText(RoadUpgrade road)
    {
        var kind = road.Tier == RoadTier.Dirt ? "개통" : "승급";
        var tier = road.Tier switch
        {
            RoadTier.Dirt => "흙길", RoadTier.Gravel => "자갈길", RoadTier.Paved => "포장도로", RoadTier.Imperial => "제국길",
            _ => throw new InvalidOperationException("Unknown upgraded road tier")
        };
        return $"[{road.Day + 1}일차] {kind}: {CityName(road.A)}–{CityName(road.B)} · {tier}";
    }

    private void NoteRoad(RoadUpgrade road) => _notes.AddLast(RoadText(road));

    private void Note(string text)
    {
        _recent.Enqueue(_notes.AddLast($"[{_sim.Day + 1}일차] {text}"));
        if (_recent.Count > 4) _notes.Remove(_recent.Dequeue());
    }
}
