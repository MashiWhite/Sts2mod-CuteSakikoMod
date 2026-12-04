using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CuteSakikoMod.CuteSakikoModCode.Systems.Role;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;

namespace CuteSakikoMod.CuteSakikoModCode.Systems.Observe;

/// <summary>
///     观察命令合集（对标 ChordCmd）。三种模式：
///     单敌人多次（target + count）、多敌人单次/多次（targets + count）、纯随机（random + count）。
/// </summary>
public static class ObserveCmd
{
    // 本场战斗：观察 count 次。random=true 时随机一名敌人；否则 target 单敌人多次。
    public static Task ObserveCombat(PlayerChoiceContext context, Player player, int count, bool random, Creature? target = null)
        => ObserveCombatCore(context, player, count, random, target == null ? null : new[] { target });

    // 本场战斗：多敌人，每个 count 次。
    public static Task ObserveCombat(PlayerChoiceContext context, Player player, IReadOnlyList<Creature> targets, int count = 1)
        => ObserveCombatCore(context, player, count, false, targets);

    // 本场战斗：纯随机 count 次。
    public static Task ObserveCombatRandom(PlayerChoiceContext context, Player player, int count = 1)
        => ObserveCombatCore(context, player, count, true, null);

    // 本局游戏：观察 count 次。random=true 时随机一名敌人；否则 target 单敌人多次。
    public static Task ObserveRun(PlayerChoiceContext context, Player player, int count, bool random, Creature? target = null)
        => ObserveRunCore(context, player, count, random, target == null ? null : new[] { target });

    // 本局游戏：多敌人，每个 count 次。
    public static Task ObserveRun(PlayerChoiceContext context, Player player, IReadOnlyList<Creature> targets, int count = 1)
        => ObserveRunCore(context, player, count, false, targets);

    // 本局游戏：纯随机 count 次。
    public static Task ObserveRunRandom(PlayerChoiceContext context, Player player, int count = 1)
        => ObserveRunCore(context, player, count, true, null);

    private static Task ObserveCombatCore(PlayerChoiceContext context, Player player, int count, bool random,
        IReadOnlyList<Creature>? targets)
    {
        foreach (var (monster, times) in Resolve(player, count, random, targets))
        {
            ObservationStorage.Observe(player, monster, times);
            RoleMoveObserver.ObserveNow(player, monster);
        }
        return Task.CompletedTask;
    }

    private static Task ObserveRunCore(PlayerChoiceContext context, Player player, int count, bool random,
        IReadOnlyList<Creature>? targets)
    {
        foreach (var (monster, times) in Resolve(player, count, random, targets))
        {
            RunObservationStorage.Observe(player, monster, times);
            RoleMoveObserver.ObserveNow(player, monster);
        }
        return Task.CompletedTask;
    }

    private static IEnumerable<(MonsterModel monster, int times)> Resolve(
        Player player, int count, bool random, IReadOnlyList<Creature>? targets)
    {
        count = Math.Max(1, count);
        var combatState = CombatManager.Instance.DebugOnlyGetState();
        if (combatState == null) yield break;
        var enemies = combatState.Enemies.Where(e => e.Monster != null).ToList();
        if (enemies.Count == 0) yield break;

        if (random)
        {
            var rng = player.RunState.Rng.UpFront;
            for (var i = 0; i < count; i++)
                yield return (rng.NextItem(enemies).Monster!, 1);
            yield break;
        }

        var chosen = (targets ?? Array.Empty<Creature>())
            .Where(t => t.Monster != null)
            .Select(t => t.Monster!)
            .ToList();
        if (chosen.Count == 0) chosen = enemies.Select(e => e.Monster!).ToList();
        foreach (var monster in chosen) yield return (monster, count);
    }
}
