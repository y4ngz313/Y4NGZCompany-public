using Y4NGZCompany.ShipSystems.Power;
using static Checks;
var battery=new ExternalBatteryStation();StartOfRound.Instance=new(){inShipPhase=true};battery.Tick();Check(!battery.Working&&!battery.Broken,"Orbit starts silent");
StartOfRound.Instance.inShipPhase=false;battery.Tick();Check(!battery.Working,"Flight stays silent before touchdown");
StartOfRound.Instance.shipHasLanded=true;battery.Tick();Check(battery.Working&&battery.WorkingVolume<=.08f,"Landed battery plays at reduced gain");
battery.DuckWorkingLoop(1);battery.Tick();Check(battery.WorkingVolume<=.0241f,"Hit feedback still ducks the quieter loop");
StartOfRound.Instance.inShipPhase=true;battery.Tick();Check(!battery.Working,"Orbit stops an existing working loop");
battery.Break();battery.Tick();Check(!battery.Broken,"Broken battery is also silent in orbit");
StartOfRound.Instance.inShipPhase=false;battery.Tick();Check(battery.Broken&&battery.BrokenVolume<=.08f&&!battery.Working,"Landed broken loop is quieter and excludes working hum");
StartOfRound.Instance.shipHasLanded=false;battery.Tick();Check(!battery.Broken,"Takeoff stops broken loop");
StartOfRound.Instance.shipHasLanded=true;battery.Tick();Check(battery.Broken,"Re-landing resumes existing broken loop");
battery.Repair();battery.Tick();Check(battery.Working&&!battery.Broken,"Repair resumes working hum and stops broken loop");
StartOfRound.Instance=null;battery.Tick();Check(!battery.Working&&!battery.Broken,"Missing ship is silent");

var alarmBattery = new ExternalBatteryStation();
StartOfRound.Instance = new() { shipHasLanded = true };
alarmBattery.Tick();
alarmBattery.StartSabotageAlarm("first-hit");
var alarm = alarmBattery.Alarm;
Check(alarm != null && alarm.isPlaying && alarm.playCount == 1, "First damage starts one alarm");
alarmBattery.StartSabotageAlarm("second-hit");
alarmBattery.Tick();
Check(ReferenceEquals(alarm, alarmBattery.Alarm) && alarm.playCount == 1, "Later hits neither duplicate nor restart the alarm");

// Failure feedback can arrive before the authoritative broken/power snapshot.
alarmBattery.StopSabotageAlarm("failure");
Check(!alarm.isPlaying, "Failure stops alarm synchronously before snapshot");
alarmBattery.StartSabotageAlarm("late-same-outage-hit");
alarmBattery.Tick();
Check(!alarm.isPlaying && alarm.playCount == 1, "Late hit cannot restart a stopped outage with stale healthy state");
alarmBattery.Break();
alarmBattery.Tick();
Check(!alarm.isPlaying, "Broken snapshot keeps alarm stopped");
alarmBattery.ResetBatteryAudio("restore");
alarmBattery.Tick();
alarmBattery.Repair();
alarmBattery.StartSabotageAlarm("next-outage");
Check(alarm.isPlaying && alarm.playCount == 2, "Restore before healthy snapshot still permits next outage");
alarmBattery.ResetBatteryAudio("reset");
Check(!alarm.isPlaying, "True round reset stops active alarm");
alarmBattery.Tick();
Check(alarm.playCount == 2 && !alarm.isPlaying, "Reset does not automatically replay alarm");
alarmBattery.StartSabotageAlarm("new-round-hit");
Check(alarm.isPlaying && alarm.playCount == 3, "New round accepts its first hit");
alarmBattery.Dispose();
Check(!alarm.isPlaying, "Disposal stops active alarm");
alarmBattery.RebuildRoot();
alarmBattery.StartSabotageAlarm("hit-after-rebuild");
alarmBattery.Tick();
Check(alarmBattery.Alarm == null, "Visual reconstruction does not re-arm the same outage");

var loadingBattery = new ExternalBatteryStation();
loadingBattery._controller.BatteryAlarmClip = null;
loadingBattery.StartSabotageAlarm("hit-before-load");
loadingBattery.Tick();
Check(loadingBattery.Alarm == null, "Unready clip leaves request pending without a silent source");
loadingBattery._controller.BatteryAlarmClip = new();
loadingBattery.Tick();
Check(loadingBattery.Alarm?.isPlaying == true && loadingBattery.Alarm.playCount == 1, "Clip readiness starts the still-active request once");
loadingBattery._controller.ShipPowerOnline = false;
loadingBattery.Tick();
Check(!loadingBattery.Alarm.isPlaying, "Power loss without break stops alarm");
loadingBattery._controller.ShipPowerOnline = true;
loadingBattery.StartSabotageAlarm("late-hit-after-power-loss");
Check(loadingBattery.Alarm.playCount == 1 && !loadingBattery.Alarm.isPlaying, "Power becoming healthy alone cannot re-arm an outage");

foreach (string boundary in new[] { "failure", "restore", "reset", "dispose" })
{
    var pendingBattery = new ExternalBatteryStation();
    pendingBattery._controller.BatteryAlarmClip = null;
    pendingBattery.StartSabotageAlarm("hit-before-load");
    if (boundary == "failure") pendingBattery.StopSabotageAlarm(boundary);
    else if (boundary == "dispose") pendingBattery.Dispose();
    else pendingBattery.ResetBatteryAudio(boundary);
    pendingBattery._controller.BatteryAlarmClip = new();
    pendingBattery.Tick();
    Check(pendingBattery.Alarm == null, $"{boundary} cancels pending playback before late clip readiness");
    if (boundary == "failure")
    {
        pendingBattery.StartSabotageAlarm("late-hit-before-snapshot");
        pendingBattery.Tick();
        Check(pendingBattery.Alarm == null, "Failure-before-load cannot restart on stale-state feedback");
    }
}

var buildingBattery = new ExternalBatteryStation();
buildingBattery.DeferRoot();
buildingBattery.StartSabotageAlarm("hit-before-root");
buildingBattery.Tick();
Check(buildingBattery.Alarm == null, "Feedback before world construction waits for an audible origin");
buildingBattery.RebuildRoot();
buildingBattery.Tick();
Check(buildingBattery.Alarm?.isPlaying == true, "Finishing construction plays the pending first hit");
var failedBuildBattery = new ExternalBatteryStation();
failedBuildBattery.DeferRoot();
failedBuildBattery.StopSabotageAlarm("failure-before-root");
failedBuildBattery.RebuildRoot();
failedBuildBattery.StartSabotageAlarm("late-hit-after-root");
failedBuildBattery.Tick();
Check(failedBuildBattery.Alarm == null, "Failure before world construction blocks late same-outage hits");

AlarmStopRows.Run();
Console.WriteLine($"PASS: {Passed} production battery ambient lifecycle checks");
