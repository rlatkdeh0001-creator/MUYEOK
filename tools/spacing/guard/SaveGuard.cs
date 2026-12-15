using System.Text.Json;
using Godot;
using Muyeok.Core;

// QA assembly only. Do not add these methods to the distributed game.
public partial class EconomyBridge
{
    private const string PriorFile = "muyeok_save_v4.json";
    private const string SurveyFile = "muyeok_save_v4_spacing150.json";
    private static void Require(bool value, string reason)
    {
        if (!value) throw new InvalidOperationException(reason);
    }

    private static byte[] Envelope(string sim) => JsonSerializer.SerializeToUtf8Bytes(new {
        saved_at = 1.0, pause_on_close = true, sim });

    public bool CheckSaveGuard()
    {
        var instances = new List<EconomyBridge>();
        EconomyBridge Boot(string dir, Balance? fixture = null)
        {
            var bridge = new EconomyBridge { UserRoot = dir + "/", UseSave = true };
            instances.Add(bridge);
            // No scene or user settings: both settings and saves belong to this unique sandbox.
            Require(bridge.SettingsPath == dir + "/muyeok_settings.json" && Path.IsPathFullyQualified(dir), "settings isolation");
            if (fixture is null) bridge._Ready();
            else bridge.OpenWorld(fixture);
            bridge.SetSpeed(0);
            return bridge;
        }

        try
        {
            Require(!UseSave && !IsInsideTree(), "QA only");
            var project = ProjectSettings.GlobalizePath("res://");
            var root = Path.Combine(project, ".godot", "save-guard-" + Guid.NewGuid().ToString("N")).Replace('\\', '/');
            var original = Balance.Load(Path.Combine(project, "tests", "fixtures", "road-28.json"));
            var legacy = Balance.Load(Path.Combine(project, "tests", "fixtures", "exp1-12.json"));
            var live = Balance.Load(Path.Combine(project, "..", "balance-data", "p0_economy.json"));
            Require(original.SaveVersion == 4 && live.SaveVersion == 4 && legacy.SaveVersion == 3, "fixture versions");
            var dir = Directory.CreateDirectory(root).FullName.Replace('\\', '/');
            var path = dir + "/" + SurveyFile;
            var prior = dir + "/" + PriorFile;
            var v3 = dir + "/muyeok_save.json";
            var oldBytes = Envelope(new Simulation(original, "tiel").Save());
            var v3Bytes = Envelope(new Simulation(legacy, "tiel").Save());
            File.WriteAllBytes(prior, oldBytes);
            File.WriteAllBytes(v3, v3Bytes);
            {
                var fresh = Boot(dir);
                Require(fresh.SavePath == path && fresh._sim.CityId == "kornfeld", "must not adopt old v4, even idle");
                Require(fresh._sim.BeginTravel("tamast"), "fresh departure");
                fresh._sim.AdvanceTime(.25);
                fresh._pauseOnClose = true;
                fresh.DebugCash(1234);
                fresh._Process(11);
                var expected = fresh._sim.Save();
                Require(File.Exists(path), "autosave not found");
                var resumed = Boot(dir);
                Require(resumed._sim.Save() == expected && resumed._sim.LegKmElapsed > 0 &&
                    resumed.Snapshot()["log"].AsString().Contains("저장된 게임을 불러왔습니다"), "new survey round trip");
                resumed._ExitTree();
            }
            Require(File.ReadAllBytes(prior).SequenceEqual(oldBytes) && File.ReadAllBytes(v3).SequenceEqual(v3Bytes), "changed prior path");
            GD.Print("PASS survey slot: fresh despite idle v4, autosave + in-transit reload, v3/v4 files unchanged");

            void Reject(string name, byte[] bytes)
            {
                var sandbox = Directory.CreateDirectory(Path.Combine(dir, name)).FullName.Replace('\\', '/');
                var source = sandbox + "/" + PriorFile;
                var target = sandbox + "/" + SurveyFile;
                File.WriteAllBytes(source, bytes);
                // Keep the real old path untouched and also force the bytes through the new reader.
                File.Copy(source, target);
                var priorBackup = target + ".bak";
                File.WriteAllText(priorBackup, "previous backup");
                var failed = Boot(sandbox);
                var log = failed.Snapshot()["log"].AsString();
                Require(failed._sim.CityId == "kornfeld" && failed._sim.ActiveJourney == null &&
                    log.Split('\n').Count(l => l.Contains("불러오기 실패")) == 1 && !log.Contains("저장된 게임을 불러왔습니다"), name + " rejection note");
                Require(!File.Exists(target), name + " bad slot not isolated");
                failed._Process(11);
                failed.NewGame();
                failed.DebugCash(5678);
                failed._pauseOnClose = true;
                failed._ExitTree();
                var next = Boot(sandbox);
                Require(next._sim.Cash == 5678 && File.ReadAllBytes(source).SequenceEqual(bytes), name + " lost original or replacement");
                Require(File.ReadAllText(priorBackup) == "previous backup" &&
                    Directory.GetFiles(sandbox, "*.bak").Count(p => File.ReadAllBytes(p).SequenceEqual(bytes)) == 1,
                    name + " backup mismatch");
                GD.Print($"PASS {name}: refused, 1 notice, original and both backups intact after autosave/new game/exit/reload");
            }

            foreach (var name in new[] { "player", "rival", "dirt", "unbuilt" })
            {
                var sim = new Simulation(original, name == "unbuilt" ? "beaumarche" : "tiel");
                var actor = name == "rival" ? sim.Rivals.Single().Sim : sim;
                Require(name switch {
                    "dirt" => actor.BeginDirectTravel("nordheim"),
                    "unbuilt" => actor.BeginDirectTravel("lerchenfeld"),
                    _ => actor.BeginTravel("tamast") }, name + " departure");
                sim.AdvanceTime(.25);
                var raw = sim.Save();
                Require(actor.LegKmElapsed > 0 && Simulation.Load(original, raw).Save() == raw && Simulation.IsCurrentSave(raw, 4), name + " control");
                try { Simulation.Load(live, raw); throw new InvalidOperationException(name + " accepted changed route"); }
                catch (InvalidDataException e) when (e.Message.Contains("Saved leg does not match")) { }
                Reject(name, Envelope(raw));
            }
            Reject("wrong-version", v3Bytes);
            Reject("malformed", [0xEF, 0xBB, 0xBF, 0x7B, 0x0D, 0x0A]);
            Reject("bad-envelope", JsonSerializer.SerializeToUtf8Bytes(new { sim = new Simulation(live, "tiel").Save() }));

            var classic = Directory.CreateDirectory(Path.Combine(dir, "legacy")).FullName.Replace('\\', '/');
            var classicPath = classic + "/muyeok_save.json";
            File.WriteAllBytes(classicPath, oldBytes);
            var classicWorld = Boot(classic, legacy);
            Require(classicWorld.SavePath == classicPath && classicWorld.Snapshot()["log"].AsString().Contains("불러오기 실패"), "v3 slot notice");
            classicWorld.DebugCash(4321);
            classicWorld._pauseOnClose = true;
            classicWorld._ExitTree();
            Require(Boot(classic, legacy)._sim.Cash == 4321 && File.ReadAllBytes(classicPath + ".bak").SequenceEqual(oldBytes), "v3 guard");
            GD.Print("PASS v3 slot: bad file backed up once, valid v3 resaved and reloaded");

            // A directory in place of the backup file blocks the rename on Windows and Unix.
            var blocked = dir + "/blocked";
            var protectedPath = blocked + "/" + SurveyFile;
            Directory.CreateDirectory(protectedPath + ".bak");
            File.WriteAllBytes(protectedPath, v3Bytes);
            var unwritable = Boot(blocked);
            Require(unwritable.Snapshot()["log"].AsString().Contains("저장하지 않습니다"), "must report blocked writes");
            unwritable.NewGame();
            unwritable.SetSpeed(0);
            unwritable._Process(11);
            unwritable.TogglePauseOnClose();
            unwritable._Notification(checked((int)NotificationWMCloseRequest));
            unwritable._ExitTree();
            Require(File.ReadAllBytes(protectedPath).SequenceEqual(v3Bytes), "unprotected file overwritten");
            GD.Print("PASS blocked backup: all writes to the failed save disabled, original unchanged");
            return true;
        }
        catch (Exception e) { GD.PushError($"FAIL save guard: {e}"); return false; }
        finally { foreach (var instance in instances) instance.Free(); }
    }
}
