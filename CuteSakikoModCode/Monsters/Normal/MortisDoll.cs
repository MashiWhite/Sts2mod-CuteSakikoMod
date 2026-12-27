using System.Collections.Generic;
using System.Threading.Tasks;
using CuteSakikoMod.RitsuAdapters;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.MonsterMoves;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Nodes.Combat;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;
using STS2RitsuLib.Scaffolding.Godot;

namespace CuteSakikoMod.CuteSakikoModCode.Monsters.Normal;

/// <summary>
///     Mortis 玩偶：玩家侧随从。基础 5 HP；切换角色时 +5 当前血量，满血时改为 +5 上限。
///     通过 MinionLib 的随从基类接入随从布局/目标/清理体系；第一版用 mutsumi.tscn 占位，后续换玩偶美术。
/// </summary>
[RegisterMonster]
public class MortisDoll : ModMinionTemplate
{
    public override int MinInitialHp => 5;
    public override int MaxInitialHp => 5;

    public override MonsterAssetProfile AssetProfile => new(
        "res://CuteSakikoMod/scenes/monster/mutsumi.tscn"
    );

    protected override NCreatureVisuals? TryCreateCreatureVisuals()
    {
        return RitsuGodotNodeFactories.CreateFromScenePath<NCreatureVisuals>(AssetProfile.VisualsScenePath!);
    }

    protected override MonsterMoveStateMachine GenerateMoveStateMachine()
    {
        // 玩偶不在普通敌人回合行动；行动由 MortisDollRolePower 在玩家回合开始时执行。
        var nothing = new MoveState("NOTHING_MOVE", (IReadOnlyList<Creature> _) => Task.CompletedTask);
        nothing.FollowUpState = nothing;
        return new MonsterMoveStateMachine(new List<MonsterState> { nothing }, nothing);
    }
}
