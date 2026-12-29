using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace EnhancedCombatAI;

/// <summary>
/// Movement speed (applied after the game's own update has set the agent's speed for the frame) and a one-time look
/// at the enemy and player animators: their parameters, every clip, and which clips actually play while an enemy runs.
/// That tells whether enemies have a real run animation or only a sped-up walk.
/// </summary>
internal static class Moves
{
    private static readonly HashSet<string> Done = new();

    /// <summary>EnemyController.Update postfix: the game has set agent.speed from speedMode; raise it where wanted.</summary>
    public static void AfterUpdate(EnemyController ec, TacSoldier s, Npc n)
    {
        var agent = ec.agent;
        if (!Util.Alive(agent) || !agent.isActiveAndEnabled) return;
        var st = ec.status;
        if (st == EnemyController.AIStatus.possessed || Util.Alive(ec.tankComponent)) return;
        int mode = ec.speedMode;
        float want = -1f;
        if (mode == 3 && Plugin.SprintSpeed.Value > 0f && (s != null || Plugin.AllEnemiesRun.Value))
            want = Mathf.Max(ec.agentSpeed, n.TopSpeed > 0f ? Mathf.Min(n.TopSpeed, Plugin.SprintSpeed.Value) : Plugin.SprintSpeed.Value);
        else if (mode == 2 && s != null && Plugin.CombatMoveSpeed.Value > 0f)
            want = Plugin.CombatMoveSpeed.Value;
        if (want > 0f && ec.agentSpeed > 0.01f && Mathf.Abs(agent.speed - want) > 0.01f) agent.speed = want;
        // Searching: a steady walking or jogging pace instead of the combat speeds.
        if (s != null && s.SpeedOverride > 0f && ec.agentSpeed > 0.01f && Mathf.Abs(agent.speed - s.SpeedOverride) > 0.01f)
            agent.speed = s.SpeedOverride;
        if (s != null)
        {
            // Follows the setting live (it used to apply only to enemies that joined a fight after a change).
            float acc = Plugin.Acceleration.Value;
            if (acc > 0f && Mathf.Abs(agent.acceleration - acc) > 0.01f) agent.acceleration = acc;
            Probe(s);
            Track(s, ec, agent);
            PointGun(s);
        }
    }

    private static readonly List<float> TopShort = new(), TopRun = new(), MoveLen = new(), MoveTime = new();

    /// <summary>
    /// Each move of a fighting enemy (from setting off to standing still): how long it was and the top speed it
    /// reached. Every 25 moves a summary goes to the log, to see whether they get anywhere near the speeds set.
    /// </summary>
    private static void Track(TacSoldier s, EnemyController ec, UnityEngine.AI.NavMeshAgent agent)
    {
        float v = Util.Flat(agent.velocity).magnitude;
        float now = Time.time;
        if (!s.MoveSeg)
        {
            if (v < 0.8f) return;
            s.MoveSeg = true;
            s.MoveTop = v;
            s.MoveMode = ec.speedMode;
            s.MoveFrom = s.Tr.position;
            s.MoveStart = now;
            return;
        }
        s.MoveTop = Mathf.Max(s.MoveTop, v);
        s.MoveMode = Mathf.Max(s.MoveMode, ec.speedMode);
        if (v > 0.3f) return;
        s.MoveSeg = false;
        float len = Util.FlatDist(s.MoveFrom, s.Tr.position);
        if (len < 0.5f) return;
        (s.MoveMode >= 3 ? TopRun : TopShort).Add(s.MoveTop);
        MoveLen.Add(len);
        MoveTime.Add(now - s.MoveStart);
        if (MoveLen.Count < 25) return;
        Plugin.L.LogInfo($"Enemy moves (last {MoveLen.Count}): {Median(MoveLen):0.0} m long and {Median(MoveTime):0.0} s typical; " +
                         $"top speed {Median(TopShort):0.0} m/s on {TopShort.Count} short moves (CombatMoveSpeed {Plugin.CombatMoveSpeed.Value:0.#}), " +
                         $"{Median(TopRun):0.0} m/s on {TopRun.Count} runs (SprintSpeed {Plugin.SprintSpeed.Value:0.#}); " +
                         $"acceleration {Plugin.Acceleration.Value:0.#}.");
        TopShort.Clear();
        TopRun.Clear();
        MoveLen.Clear();
        MoveTime.Clear();
    }

    private static float Median(List<float> l)
    {
        if (l.Count == 0) return 0f;
        var a = l.ToArray();
        Array.Sort(a);
        return a[a.Length / 2];
    }

    /// <summary>
    /// The game points the gun along the body's look, which turns toward the aim point with a lag (measured: it added
    /// about a quarter of the miss at 30 m). Once the body or its look faces the aim point to within 25 degrees, the gun's own aim
    /// point (Shoot.shootDirection, used by the shots and the arm IK) goes straight to where the soldier aims. Called
    /// after the game's update (for the arms) and right before the game fires (so the shot uses this frame's aim).
    /// </summary>
    internal static void PointGun(TacSoldier s)
    {
        if (!s.WantsFire || !Util.Alive(s.Gun)) return;
        var look = s.LastLook;
        var to = Util.Flat(look - s.Tr.position);
        var fwd = Util.Flat(s.Tr.forward);
        if (to.sqrMagnitude < 0.25f || fwd.sqrMagnitude < 1e-4f) return;
        if (Vector3.Angle(fwd, to) > 25f && Vector3.Angle(Util.Flat(s.Ec.lookrot * Vector3.forward), to) > 25f) return;
        s.Gun.shootDirection = look;
    }

    /// <summary>The first time an enemy with this animator runs fast, write down which clips are playing.</summary>
    private static void Probe(TacSoldier s)
    {
        var anim = s.Ec.anim;
        if (!Util.Alive(anim) || !Util.Alive(s.Agent)) return;
        float v = Util.Flat(s.Agent.velocity).magnitude;
        if (v < 3.6f)
        {
            s.RunningSince = -1f;
            return;
        }
        float now = Time.time;
        if (s.RunningSince < 0f)
        {
            s.RunningSince = now;
            return;
        }
        if (now - s.RunningSince < 0.6f) return;
        string key = "run:" + ControllerName(anim);
        if (Done.Contains(key)) return;
        Done.Add(key);
        Plugin.L.LogInfo($"Running enemy '{s.Label}' at {v:0.0} m/s (Vertical {anim.GetFloat("Vertical"):0.00}, Horizontal " +
                         $"{anim.GetFloat("Horizontal"):0.00}, MovementSpeed {anim.GetFloat("MovementSpeed"):0.00}): layer 0 plays {Playing(anim, 0)}" +
                         (anim.layerCount > 1 ? $"; layer 1 plays {Playing(anim, 1)}" : ""));
    }

    private static string Playing(Animator anim, int layer)
    {
        try
        {
            var infos = anim.GetCurrentAnimatorClipInfo(layer);
            if (infos == null || infos.Length == 0) return "nothing";
            var sb = new StringBuilder();
            for (int i = 0; i < infos.Length; i++)
            {
                var ci = infos[i];
                var clip = ci.clip;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(Util.Alive(clip) ? clip.name : "?").Append(' ').Append(ci.weight.ToString("0.00"));
            }
            return sb.ToString();
        }
        catch (Exception e)
        {
            return "? (" + e.Message + ")";
        }
    }

    private static string ControllerName(Animator anim)
    {
        try
        {
            var rac = anim.runtimeAnimatorController;
            return Util.Alive(rac) ? rac.name : "?";
        }
        catch
        {
            return "?";
        }
    }

    /// <summary>Once per animator controller: its parameters, layers and clips, the enemy's own run speed and agent.</summary>
    public static void Describe(EnemyController ec)
    {
        try
        {
            var anim = ec.anim;
            if (!Util.Alive(anim)) return;
            string name = ControllerName(anim);
            if (!Done.Add("enemy:" + name)) return;
            var agent = ec.agent;
            Plugin.L.LogInfo($"Enemy animator '{name}' on '{ec.gameObject.name}': {Details(anim)}; game run speed {ec.runSpeed:0.0} m/s, " +
                             (Util.Alive(agent) ? $"agent speed {agent.speed:0.0}, acceleration {agent.acceleration:0.0}, turn {agent.angularSpeed:0}, " +
                                                  $"base offset {agent.baseOffset:0.00}" : "no agent"));
            var pm = ec.controllerMovement;
            if (Util.Alive(pm) && Done.Add("player"))
            {
                var anims = pm.attachedAnimator;
                if (anims != null)
                    for (int i = 0; i < anims.Length; i++)
                        if (Util.Alive(anims[i]))
                            Plugin.L.LogInfo($"Player animator {i} '{ControllerName(anims[i])}' on '{anims[i].gameObject.name}': {Details(anims[i])}");
            }
        }
        catch (Exception e)
        {
            Util.Warn("anim-describe", e);
        }
    }

    private static string Details(Animator anim)
    {
        var sb = new StringBuilder();
        sb.Append($"humanoid {anim.isHuman}, layers [");
        for (int i = 0; i < anim.layerCount; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append(anim.GetLayerName(i));
        }
        sb.Append("], parameters [");
        var ps = anim.parameters;
        if (ps != null)
            for (int i = 0; i < ps.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(ps[i].name).Append(':').Append(ps[i].type.ToString());
            }
        sb.Append("], clips [");
        var rac = anim.runtimeAnimatorController;
        if (Util.Alive(rac))
        {
            var clips = rac.animationClips;
            var seen = new HashSet<string>();
            if (clips != null)
                for (int i = 0; i < clips.Length; i++)
                {
                    var c = clips[i];
                    if (!Util.Alive(c) || !seen.Add(c.name)) continue;
                    if (seen.Count > 1) sb.Append(", ");
                    sb.Append(c.name).Append(' ').Append(c.length.ToString("0.00")).Append('s');
                }
        }
        sb.Append(']');
        return sb.ToString();
    }
}
