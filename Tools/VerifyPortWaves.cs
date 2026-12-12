// Run from the project root with Unity in Play Mode, after entering solo preparation.
// unity cmd script eval --file Tools/VerifyPortWaves.cs
// This opt-in, accelerated simulation only affects the running solo session.
// It simulates a defender within nine metres of the objective. Read Temp/PortRunQA.txt for the result.
using UnityEngine;
using UnityEditor;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Orcos4.Multiplayer;
using Orcos4.Gameplay;

var wave = Object.FindAnyObjectByType<SalouWaveManager>();
var coop = Object.FindAnyObjectByType<SalouCoopManager>();
var lobby = Object.FindAnyObjectByType<SalouCoopLobbyUI>();
var finder = Object.FindAnyObjectByType<SalouPortPathfinder>();
if (!EditorApplication.isPlaying || !wave || !lobby || !coop || !finder) return "Play the PortDeSalou scene first.";
if (coop.IsLobbyOpen || coop.IsInRoom || !wave.MatchStarted || wave.State!=MatchState.Prep || wave.CurrentWave!=1 || wave.IsPrepCountdownActive) return "Start a fresh solo match first.";
const string logFile="Temp/PortRunQA.txt";
if (SessionState.GetBool("Orcos.PortRunActive",false)) return "Already running";
SessionState.SetBool("Orcos.PortRunActive",true);
var speed=Time.timeScale;
float maxDt=Time.maximumDeltaTime;
Time.maximumDeltaTime=.13f;
Time.timeScale=5f;
float started=Time.time;
float mark=started;
float progress=started;
int number=0, expected=0, count=0, lastActive=0;
int validatedWaves=0;
int previousKills=0;
bool voted=false, bossSeen=false, finished=false;
float lastPositions=0;
var defended = new List<EnemyAgent>();
File.WriteAllText(logFile, "Start: "+wave.CurrentDifficulty+", hp="+wave.RiftHealth+", gold="+wave.Gold+"\n");
void Log(string s)=>File.AppendAllText(logFile,"+"+(Time.time-started).ToString("F1")+"s "+s+"\n");
void End(string message)
{
    EditorApplication.update-=Step;
    SessionState.EraseBool("Orcos.PortRunActive");
    if (EditorApplication.isPlaying) { Time.timeScale=speed; Time.maximumDeltaTime=maxDt; }
    Log(message);
}
void Step()
{
    try
    {
        if(!EditorApplication.isPlaying || !wave || !finder || coop.IsInRoom || coop.IsLobbyOpen) { End("Stopped: scene or mode changed"); return; }
        if (finished) return;
        if(wave.State==MatchState.Defeat) {End("FAIL defeat");return;}
        if(wave.State==MatchState.Victory)
        {
            finished=true;
            bool ok = validatedWaves==wave.TotalWaves && wave.TotalKills==expected && wave.RiftHealth==wave.MaxRiftHealth && bossSeen;
            End((ok ? "PASS" : "FAIL")+" Victory. Waves="+validatedWaves+" kills="+wave.TotalKills+"/"+expected+" heroGold="+wave.Gold+" rift="+wave.RiftHealth+" boss="+bossSeen+" defended="+count);return;
        }
        if (wave.CurrentWave!=number)
        {
            if (number>0 && wave.TotalKills!=expected) {End($"FAIL wave {number} {wave.TotalKills}/{expected}");return;}
            if (wave.State!=MatchState.Prep || wave.IsPrepCountdownActive) {End("FAIL auto-start");return;}
            number=wave.CurrentWave;
            voted=false;mark=Time.time;lastActive=0;progress=mark;
            Log($"Prep {number}, kills={wave.TotalKills}, gold={wave.Gold}");
        }
        if (wave.State==MatchState.Prep)
        {
            if (!voted)
            {
                if (wave.IsPrepCountdownActive) {End("FAIL unexpected countdown");return;}
                if (Time.time-mark<1.6f) return;
                wave.LaunchNextWaveNow();
                if(!wave.IsPrepCountdownActive || Mathf.Abs(wave.PrepTimeRemaining-wave.allReadyCountdownSeconds)>.1f)
                    {End("FAIL no vote");return;}
                voted=true;mark=Time.time;
            }
            if(Time.time-mark>5f)End("FAIL timer stuck");
            return;
        }
        if (lastActive!=number)
        {
            if (!voted || Time.time-mark<2.8f) {End("FAIL early start");return;}
            validatedWaves++;lastActive=number;
            expected+=wave.EnemiesRemaining;
            Log($"Wave {number}: {wave.EnemiesRemaining} after {Time.time-mark:F2}s");
        }
        if(Time.time-mark>220 || Time.time-started>1080) {End("FAIL timeout");return;}
        if (Time.time-lastPositions < .12f) return;
        lastPositions=Time.time;
        var active=Object.FindObjectsByType<EnemyAgent>().Where(e=>e && !e.IsDead && !e.isRemoteControlled).ToArray();
        defended.Clear();
        foreach(var e in active)
        {
            if (e.IsBoss && !bossSeen)
            {
                if(number!=5 || e.DisplayName!=SalouWaveManager.BossTitle) { End("FAIL boss: "+e.DisplayName);return; }
                bossSeen=true;Log(e.DisplayName+" hp="+e.MaxHealth);
            }
            if ((e.transform.position-finder.RiftPos).sqrMagnitude<9f*9f) defended.Add(e);
        }
        foreach(var e in defended) if(e && !e.IsDead) { e.TakeHit(50000f,Vector3.zero);count++; }
        if (wave.TotalKills!=previousKills) {previousKills=wave.TotalKills;progress=Time.time;}
        if (Time.time-progress>22f)
        {
            Log($"Active {active.Length} kills={wave.TotalKills} rift={wave.RiftHealth} "+string.Join(" | ",active.Take(3).Select(e=>e.transform.position.ToString())));
            progress=Time.time;
        }
    }
    catch (System.Exception ex) {End("EXCEPTION "+ex);}
}
EditorApplication.update+=Step;
return "Play Mode verification started";

