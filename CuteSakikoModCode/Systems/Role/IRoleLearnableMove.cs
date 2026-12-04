namespace CuteSakikoMod.CuteSakikoModCode.Systems.Role;

/// <summary>
///     声明式接口：其他 mod 的怪物实现它，直接给出每个 move 的角色效果。
///     优先级：本接口 &gt; L3 内置表 &gt; L2 观察 &gt; L1 意图 &gt; 回退。
/// </summary>
public interface IRoleLearnableMove
{
    bool TryGetRoleEffect(string moveId, out RoleEffects effects);
}
