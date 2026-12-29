using System;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.AI;

namespace EnhancedCombatAI;

/// <summary>
/// Yes/no questions to Unity that the game itself never asks. BepInEx's wrappers read four bytes of an answer that's only one byte
/// long, and the rest is whatever was there before: "no" comes out as "yes" (these two always did). So they're asked directly here.
/// Tools/StripAudit finds such questions.
/// </summary>
internal static class Engine
{
    private delegate byte AboutAgent(IntPtr agent);
    private delegate byte AboutState(IntPtr animator, int layer, int state);

    private static readonly AboutAgent OnOffMeshLink = IL2CPP.ResolveICall<AboutAgent>("UnityEngine.AI.NavMeshAgent::get_isOnOffMeshLink");
    private static readonly AboutState StateThere = IL2CPP.ResolveICall<AboutState>("UnityEngine.Animator::HasState");

    /// <summary>NavMeshAgent.isOnOffMeshLink: it's on its way over a link between two pieces of floor.</summary>
    public static bool OnLink(NavMeshAgent agent) => OnOffMeshLink(agent.Pointer) != 0;

    /// <summary>Animator.HasState.</summary>
    public static bool HasState(Animator anim, int layer, int state) => StateThere(anim.Pointer, layer, state) != 0;
}
