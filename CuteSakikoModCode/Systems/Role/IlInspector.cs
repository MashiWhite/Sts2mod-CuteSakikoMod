using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

namespace CuteSakikoMod.CuteSakikoModCode.Systems.Role;

/// <summary>从 move 方法体里扫出来的一条数值线索（格挡/治疗/加层数/攻击次数）。</summary>
public enum IlEffectKind
{
    Block,
    Heal,
    ApplyPower,
    HitCount,
    Damage,
    Summon
}

/// <summary>数值线索的取值来源：常量，或一个可以反射读的字段/属性。</summary>
public readonly struct IlAmount
{
    public readonly bool HasConstant;
    public readonly decimal Constant;
    public readonly MemberInfo? Member;
    public readonly bool Negated;

    public IlAmount(bool hasConstant, decimal constant, MemberInfo? member, bool negated = false)
    {
        HasConstant = hasConstant;
        Constant = constant;
        Member = member;
        Negated = negated;
    }

    public static readonly IlAmount None = default;

    public bool IsNone => !HasConstant && Member == null;

    public override string ToString() =>
        (Negated ? "-" : "") + (HasConstant ? Constant.ToString("0.####") : Member?.Name ?? "<none>");
}

public enum IlBuffTarget
{
    Self,
    AlliesOnly,
    SelfAndAllies
}

public sealed class IlEffect
{
    public IlEffectKind Kind { get; init; }
    public IlAmount Amount { get; init; }
    public string? PowerTypeName { get; init; }
    public string? SummonTypeName { get; init; }
    public IlBuffTarget BuffTarget { get; init; } = IlBuffTarget.Self;
}

/// <summary>
///     对单个方法体的分析结果：扫到的数值线索 + 方法里出现过的数值成员（按名字索引，供回退取值）。
/// </summary>
public sealed class IlAnalysis
{
    private readonly IReadOnlyDictionary<string, MemberInfo> _numericMembers;

    internal IlAnalysis(IReadOnlyList<IlEffect> effects, IReadOnlyDictionary<string, MemberInfo> numericMembers)
    {
        Effects = effects;
        _numericMembers = numericMembers;
    }

    public IReadOnlyList<IlEffect> Effects { get; }

    /// <summary>把一条线索解析成实际数值；读不到返回 null。</summary>
    public decimal? Resolve(IlAmount amount, object target)
    {
        var value = ResolveRaw(amount, target);
        if (value == null) return null;
        return amount.Negated ? -value.Value : value.Value;
    }

    private decimal? ResolveRaw(IlAmount amount, object target)
    {
        if (amount.HasConstant) return amount.Constant;
        if (amount.Member == null) return null;

        var value = ToDecimal(ReadMember(amount.Member, target));
        if (value != null) return value;

        // 局部显示类（CS$<>8__localsN）里的字段本体读不到，按同名成员回到怪物实例上取。
        var name = StripGetterPrefix(amount.Member.Name);
        if (_numericMembers.TryGetValue(name, out var alt) && !ReferenceEquals(alt, amount.Member))
            return ToDecimal(ReadMember(alt, target));

        return null;
    }

    internal static string StripGetterPrefix(string name) =>
        name.StartsWith("get_", StringComparison.Ordinal) ? name.Substring(4) : name;

    internal static object? ReadMember(MemberInfo member, object target)
    {
        try
        {
            switch (member)
            {
                case PropertyInfo property:
                {
                    var getter = property.GetMethod;
                    if (getter == null) return null;
                    if (getter.IsStatic) return property.GetValue(null);
                    return property.DeclaringType != null && property.DeclaringType.IsInstanceOfType(target)
                        ? property.GetValue(target)
                        : null;
                }
                case FieldInfo field:
                {
                    if (field.IsStatic) return field.GetValue(null);
                    return field.DeclaringType != null && field.DeclaringType.IsInstanceOfType(target)
                        ? field.GetValue(target)
                        : null;
                }
            }
        }
        catch
        {
            // 属性 getter 内部依赖战斗状态时可能抛异常；读不到就当没有。
        }

        return null;
    }

    internal static decimal? ToDecimal(object? value)
    {
        try
        {
            return value switch
            {
                decimal d => d,
                int i => i,
                long l => l,
                short s => s,
                byte b => b,
                sbyte sb => sb,
                uint ui => ui,
                ulong ul => ul,
                float f => (decimal)f,
                double db => (decimal)db,
                _ => null
            };
        }
        catch
        {
            return null;
        }
    }
}

/// <summary>
///     极简 IL 读取器：只用 System.Reflection，不引入第三方 IL/反编译库（游戏命令类型只做 typeof 匹配）。
///     把 MoveState 的 perform 方法（异步状态机的 MoveNext）拆成指令，按线性扫描做一次近似栈模拟，
///     找出 DamageCmd.Attack / CreatureCmd.GainBlock / CreatureCmd.Heal / PowerCmd.Apply / WithHitCount
///     的数值参数来自哪个常量或哪个字段/属性。目标版本 0.114；0.107~0.113 的写法一致。
/// </summary>
public static class IlInspector
{
    private static readonly OpCode[] OneByte = new OpCode[0x100];
    private static readonly OpCode[] TwoByte = new OpCode[0x100];
    private static readonly ConcurrentDictionary<MethodBase, IlAnalysis> Cache = new();
    private static readonly ConcurrentDictionary<MethodInfo, PropertyInfo?> PropertyOfGetter = new();

    private static readonly OpCode[] LdargShort =
        [OpCodes.Ldarg_0, OpCodes.Ldarg_1, OpCodes.Ldarg_2, OpCodes.Ldarg_3];

    private static readonly OpCode[] LdlocShort =
        [OpCodes.Ldloc_0, OpCodes.Ldloc_1, OpCodes.Ldloc_2, OpCodes.Ldloc_3];

    private static readonly OpCode[] StlocShort =
        [OpCodes.Stloc_0, OpCodes.Stloc_1, OpCodes.Stloc_2, OpCodes.Stloc_3];

    static IlInspector()
    {
        foreach (var field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (field.GetValue(null) is not OpCode op) continue;
            var value = (ushort)op.Value;
            if (value < 0x100) OneByte[value] = op;
            else if ((value & 0xFF00) == 0xFE00) TwoByte[value & 0xFF] = op;
        }
    }

    public static IlAnalysis Analyze(MethodBase method) =>
        Cache.GetOrAdd(method, static m =>
        {
            try
            {
                return AnalyzeCore(m);
            }
            catch
            {
                // 其他 mod 的奇怪 IL 不能把战斗开始搞崩；读不到就全留给 L2。
                return new IlAnalysis(Array.Empty<IlEffect>(), new Dictionary<string, MemberInfo>());
            }
        });

    private static IlAnalysis AnalyzeCore(MethodBase method)
    {
        var instructions = Decode(method);
        var body = method.GetMethodBody();
        var localValues = new StackValue[body?.LocalVariables.Count ?? 0];
        var stack = new List<StackValue>(16);
        var effects = new List<IlEffect>();

        var branchTargets = new HashSet<int>();
        foreach (var instruction in instructions)
            if (instruction.Targets != null)
                foreach (var target in instruction.Targets)
                    branchTargets.Add(target);

        var sawTeammates = false;
        var sawWhere = false;
        foreach (var ins in instructions)
        {
            // 分支落点处求值栈一般已清空（编译器在 await 边界不会留半截栈）。
            if (branchTargets.Contains(ins.Offset)) stack.Clear();

            var op = ins.Op;

            if (op == OpCodes.Nop || op == OpCodes.Break ||
                op == OpCodes.Constrained || op == OpCodes.Readonly || op == OpCodes.Volatile ||
                op == OpCodes.Tailcall || op == OpCodes.Unaligned)
                continue;

            if (LdargShort.Contains(op) || op == OpCodes.Ldarg_S || op == OpCodes.Ldarg ||
                op == OpCodes.Ldarga_S || op == OpCodes.Ldarga)
            {
                Push(stack, StackValue.Unknown);
                continue;
            }

            if (LdlocShort.Contains(op))
            {
                Push(stack, LocalAt(localValues, Array.IndexOf(LdlocShort, op)));
                continue;
            }

            if (op == OpCodes.Ldloc_S || op == OpCodes.Ldloc || op == OpCodes.Ldloca_S || op == OpCodes.Ldloca)
            {
                Push(stack, LocalAt(localValues, OperandIndex(ins)));
                continue;
            }

            if (StlocShort.Contains(op))
            {
                StoreLocal(localValues, Array.IndexOf(StlocShort, op), Pop(stack));
                continue;
            }

            if (op == OpCodes.Stloc_S || op == OpCodes.Stloc)
            {
                StoreLocal(localValues, OperandIndex(ins), Pop(stack));
                continue;
            }

            if (op == OpCodes.Starg_S || op == OpCodes.Starg)
            {
                Pop(stack);
                continue;
            }

            // ---- 常量 ----
            if (op.Value >= 0x15 && op.Value <= 0x1E) // ldc.i4.m1 ~ ldc.i4.8
            {
                Push(stack, StackValue.OfConst(op.Value - 0x16));
                continue;
            }

            if (op == OpCodes.Ldc_I4_S || op == OpCodes.Ldc_I4)
            {
                Push(stack, StackValue.OfConst(Convert.ToDecimal(ins.Operand)));
                continue;
            }

            if (op == OpCodes.Ldc_I8 || op == OpCodes.Ldc_R4 || op == OpCodes.Ldc_R8)
            {
                Push(stack, StackValue.OfConst(Convert.ToDecimal(ins.Operand)));
                continue;
            }

            if (op == OpCodes.Ldnull || op == OpCodes.Ldstr || op == OpCodes.Ldtoken)
            {
                Push(stack, StackValue.Unknown);
                continue;
            }

            if (op == OpCodes.Dup)
            {
                Push(stack, stack.Count > 0 ? stack[^1] : StackValue.Unknown);
                continue;
            }

            if (op == OpCodes.Pop)
            {
                Pop(stack);
                continue;
            }

            // ---- 字段 ----
            if (op == OpCodes.Ldfld || op == OpCodes.Ldflda)
            {
                Pop(stack);
                Push(stack, ins.Member is FieldInfo { } instanceField && IsNumeric(instanceField.FieldType)
                    ? StackValue.OfMember(instanceField)
                    : StackValue.Unknown);
                continue;
            }

            if (op == OpCodes.Ldsfld || op == OpCodes.Ldsflda)
            {
                Push(stack, ins.Member is FieldInfo { } staticField && IsNumeric(staticField.FieldType)
                    ? StackValue.OfMember(staticField)
                    : StackValue.Unknown);
                continue;
            }

            if (op == OpCodes.Stfld || op == OpCodes.Stobj || op == OpCodes.Cpobj)
            {
                Pop(stack);
                Pop(stack);
                continue;
            }

            if (op == OpCodes.Stsfld)
            {
                Pop(stack);
                continue;
            }

            // ---- 调用 ----
            if (op == OpCodes.Call || op == OpCodes.Callvirt)
            {
                var callee = ins.Member as MethodBase;
                if (callee == null)
                {
                    stack.Clear();
                    continue;
                }

                var parameters = callee.GetParameters();
                var argCount = parameters.Length + (callee.IsStatic ? 0 : 1);
                var args = new StackValue[argCount];
                for (var i = argCount - 1; i >= 0; i--) args[i] = Pop(stack);

                // int → decimal 之类的转换：保持原线索继续往下传。
                var returnType = callee is MethodInfo methodInfo ? methodInfo.ReturnType : typeof(void);
                if (argCount == 1 && callee.Name == "op_UnaryNegation")
                {
                    Push(stack, args[0].WithNegated(!args[0].Negated));
                    continue;
                }

                if (argCount == 1 &&
                    (callee.Name.StartsWith("op_Implicit", StringComparison.Ordinal) ||
                     callee.Name.StartsWith("op_Explicit", StringComparison.Ordinal)) &&
                    IsNumeric(returnType))
                {
                    Push(stack, args[0]);
                    continue;
                }

                // 追踪强化目标：GetTeammatesOf/GetCreaturesOnSide → 全体；再经过 Where → 只给其他盟友。
                if (callee.Name is "GetTeammatesOf" or "GetCreaturesOnSide")
                {
                    sawTeammates = true;
                    sawWhere = false;
                }
                else if (callee.Name == "Where" && sawTeammates)
                {
                    sawWhere = true;
                }

                var buffTarget = sawTeammates
                    ? (sawWhere ? IlBuffTarget.AlliesOnly : IlBuffTarget.SelfAndAllies)
                    : IlBuffTarget.Self;

                CollectEffect(callee, args, effects, buffTarget);

                if (callee.DeclaringType == typeof(MegaCrit.Sts2.Core.Commands.PowerCmd) && callee.Name == "Apply")
                {
                    sawTeammates = false;
                    sawWhere = false;
                }

                if (callee.IsSpecialName && callee.Name.StartsWith("get_", StringComparison.Ordinal) &&
                    parameters.Length == 0 && IsNumeric(returnType) && callee is MethodInfo getter)
                {
                    var property = FindProperty(getter);
                    if (property != null)
                    {
                        Push(stack, StackValue.OfMember(property));
                        continue;
                    }
                }

                Push(stack, StackValue.Unknown);
                continue;
            }

            if (op == OpCodes.Newobj)
            {
                var ctor = ins.Member as ConstructorInfo;
                var count = ctor?.GetParameters().Length ?? 0;
                var args = new StackValue[count];
                for (var i = count - 1; i >= 0; i--) args[i] = Pop(stack);

                // 3m 这类 decimal 常量：newobj decimal::.ctor(int32)。
                if (ctor?.DeclaringType == typeof(decimal) && count == 1 && args[0].IsConst)
                    Push(stack, StackValue.OfConst(args[0].Constant).WithNegated(args[0].Negated));
                else
                    Push(stack, StackValue.Unknown);
                continue;
            }

            if (op == OpCodes.Calli)
            {
                stack.Clear();
                continue;
            }

            // ---- 控制流 ----
            if (op == OpCodes.Br || op == OpCodes.Br_S || op == OpCodes.Leave || op == OpCodes.Leave_S ||
                op == OpCodes.Jmp)
                continue;

            if (op == OpCodes.Brtrue || op == OpCodes.Brtrue_S || op == OpCodes.Brfalse || op == OpCodes.Brfalse_S ||
                op == OpCodes.Beq || op == OpCodes.Beq_S || op == OpCodes.Bne_Un || op == OpCodes.Bne_Un_S ||
                op == OpCodes.Bge || op == OpCodes.Bge_S || op == OpCodes.Bgt || op == OpCodes.Bgt_S ||
                op == OpCodes.Ble || op == OpCodes.Ble_S || op == OpCodes.Blt || op == OpCodes.Blt_S ||
                op == OpCodes.Bge_Un || op == OpCodes.Bge_Un_S || op == OpCodes.Bgt_Un || op == OpCodes.Bgt_Un_S ||
                op == OpCodes.Ble_Un || op == OpCodes.Ble_Un_S || op == OpCodes.Blt_Un || op == OpCodes.Blt_Un_S)
            {
                Pop(stack);
                continue;
            }

            if (op == OpCodes.Switch)
            {
                Pop(stack);
                continue;
            }

            if (op == OpCodes.Ret)
            {
                stack.Clear();
                continue;
            }

            if (op == OpCodes.Throw || op == OpCodes.Rethrow || op == OpCodes.Endfinally || op == OpCodes.Endfilter)
            {
                stack.Clear();
                continue;
            }

            // ---- 运算 / 转换：都当"未知"，但保留单目转换的线索 ----
            if (op == OpCodes.Neg)
            {
                var negated = Pop(stack);
                Push(stack, negated.WithNegated(!negated.Negated));
                continue;
            }

            if (op == OpCodes.Conv_I1 || op == OpCodes.Conv_I2 || op == OpCodes.Conv_I4 || op == OpCodes.Conv_I8 ||
                op == OpCodes.Conv_R4 || op == OpCodes.Conv_R8 || op == OpCodes.Conv_U1 || op == OpCodes.Conv_U2 ||
                op == OpCodes.Conv_U4 || op == OpCodes.Conv_U8 || op == OpCodes.Conv_R_Un ||
                op == OpCodes.Box || op == OpCodes.Unbox || op == OpCodes.Unbox_Any ||
                op == OpCodes.Castclass || op == OpCodes.Isinst || op == OpCodes.Ldobj ||
                op == OpCodes.Not)
            {
                Push(stack, Pop(stack));
                continue;
            }

            if (op == OpCodes.Add || op == OpCodes.Add_Ovf || op == OpCodes.Add_Ovf_Un ||
                op == OpCodes.Sub || op == OpCodes.Sub_Ovf || op == OpCodes.Sub_Ovf_Un ||
                op == OpCodes.Mul || op == OpCodes.Mul_Ovf || op == OpCodes.Mul_Ovf_Un ||
                op == OpCodes.Div || op == OpCodes.Div_Un || op == OpCodes.Rem || op == OpCodes.Rem_Un ||
                op == OpCodes.And || op == OpCodes.Or || op == OpCodes.Xor || op == OpCodes.Shl || op == OpCodes.Shr ||
                op == OpCodes.Shr_Un || op == OpCodes.Ceq || op == OpCodes.Cgt || op == OpCodes.Cgt_Un ||
                op == OpCodes.Clt || op == OpCodes.Clt_Un)
            {
                Pop(stack);
                Pop(stack);
                Push(stack, StackValue.Unknown);
                continue;
            }

            if (op == OpCodes.Initobj || op == OpCodes.Ldelem || op == OpCodes.Ldelema ||
                op == OpCodes.Ldelem_I1 || op == OpCodes.Ldelem_U1 || op == OpCodes.Ldelem_I2 ||
                op == OpCodes.Ldelem_U2 || op == OpCodes.Ldelem_I4 || op == OpCodes.Ldelem_U4 ||
                op == OpCodes.Ldelem_I8 || op == OpCodes.Ldelem_R4 || op == OpCodes.Ldelem_R8 ||
                op == OpCodes.Ldelem_Ref || op == OpCodes.Ldelem)
            {
                Pop(stack);
                if (op != OpCodes.Initobj) Pop(stack);
                Push(stack, StackValue.Unknown);
                continue;
            }

            if (op == OpCodes.Stelem || op == OpCodes.Stelem || op == OpCodes.Stelem_I ||
                op == OpCodes.Stelem_I1 || op == OpCodes.Stelem_I2 || op == OpCodes.Stelem_I4 ||
                op == OpCodes.Stelem_I8 || op == OpCodes.Stelem_R4 || op == OpCodes.Stelem_R8 ||
                op == OpCodes.Stelem_Ref)
            {
                Pop(stack);
                Pop(stack);
                Pop(stack);
                continue;
            }

            if (op == OpCodes.Newarr || op == OpCodes.Localloc || op == OpCodes.Sizeof || op == OpCodes.Arglist)
            {
                if (op == OpCodes.Newarr) Pop(stack);
                Push(stack, StackValue.Unknown);
                continue;
            }

            if (op == OpCodes.Stind_I || op == OpCodes.Stind_I1 || op == OpCodes.Stind_I2 || op == OpCodes.Stind_I4 ||
                op == OpCodes.Stind_I8 || op == OpCodes.Stind_R4 || op == OpCodes.Stind_R8 ||
                op == OpCodes.Stind_Ref)
            {
                Pop(stack);
                Pop(stack);
                continue;
            }

            if (op == OpCodes.Ldind_I || op == OpCodes.Ldind_I1 || op == OpCodes.Ldind_I2 || op == OpCodes.Ldind_I4 ||
                op == OpCodes.Ldind_I8 || op == OpCodes.Ldind_R4 || op == OpCodes.Ldind_R8 ||
                op == OpCodes.Ldind_Ref)
            {
                Pop(stack);
                Push(stack, StackValue.Unknown);
                continue;
            }

            // 其余指令按"无栈效果"处理，保持线性扫描继续。
        }

        var numericMembers = BuildMemberIndex(instructions);
        return new IlAnalysis(effects, numericMembers);
    }

    private static void CollectEffect(MethodBase callee, StackValue[] args, List<IlEffect> effects,
        IlBuffTarget buffTarget = IlBuffTarget.Self)
    {
        var declaringType = callee.DeclaringType;
        if (declaringType == null) return;

        if (declaringType == typeof(MegaCrit.Sts2.Core.Commands.CreatureCmd))
        {
            if (callee.Name == "Add")
            {
                // 召唤：泛型 Add<T> 能拿到被召唤的怪物类型；非泛型 Add(monster,...) 只能标记为召唤。
                var summonName = callee.IsGenericMethod
                    ? callee.GetGenericArguments().FirstOrDefault()?.Name
                    : null;
                effects.Add(new IlEffect { Kind = IlEffectKind.Summon, SummonTypeName = summonName });
                return;
            }

            if (callee.Name == "GainBlock")
                Add(effects, IlEffectKind.Block, args, callee, "amount");
            else if (callee.Name == "Heal")
                Add(effects, IlEffectKind.Heal, args, callee, "amount");
            return;
        }

        if (declaringType == typeof(MegaCrit.Sts2.Core.Commands.DamageCmd) && callee.Name == "Attack")
        {
            Add(effects, IlEffectKind.Damage, args, callee, "damagePerHit");
            return;
        }

        if (declaringType == typeof(MegaCrit.Sts2.Core.Commands.Builders.AttackCommand) &&
            callee.Name == "WithHitCount")
        {
            Add(effects, IlEffectKind.HitCount, args, callee, "hitCount");
            return;
        }

        if (declaringType == typeof(MegaCrit.Sts2.Core.Commands.PowerCmd) && callee.Name == "Apply")
        {
            var powerName = callee.IsGenericMethod
                ? callee.GetGenericArguments().FirstOrDefault()?.Name
                : null;
            var amount = FindArgument(args, callee, "amount");
            if (amount == null) return;
            effects.Add(new IlEffect
            {
                Kind = IlEffectKind.ApplyPower,
                Amount = amount.Value,
                PowerTypeName = powerName,
                BuffTarget = buffTarget
            });
        }
    }

    private static void Add(List<IlEffect> effects, IlEffectKind kind, StackValue[] args, MethodBase callee,
        string parameterName)
    {
        var amount = FindArgument(args, callee, parameterName);
        if (amount == null) return;
        effects.Add(new IlEffect { Kind = kind, Amount = amount.Value });
    }

    private static IlAmount? FindArgument(StackValue[] args, MethodBase callee, string parameterName)
    {
        var parameters = callee.GetParameters();
        var parameterIndex = Array.FindIndex(parameters,
            p => string.Equals(p.Name, parameterName, StringComparison.Ordinal));
        if (parameterIndex < 0) return null;

        var argumentIndex = parameterIndex + (callee.IsStatic ? 0 : 1);
        if (argumentIndex < 0 || argumentIndex >= args.Length) return null;

        var value = args[argumentIndex];
        if (value.IsConst) return new IlAmount(true, value.Constant, null, value.Negated);
        if (value.Member != null) return new IlAmount(false, 0m, value.Member, value.Negated);
        return null;
    }

    private static Dictionary<string, MemberInfo> BuildMemberIndex(IReadOnlyList<IlInstruction> instructions)
    {
        var index = new Dictionary<string, MemberInfo>(StringComparer.Ordinal);
        foreach (var ins in instructions)
            if (ins.Member is FieldInfo field && IsNumeric(field.FieldType))
                index[field.Name] = field;
        // 属性优先于同名字段（属性才是怪物实例上的真实取值口）。
        foreach (var ins in instructions)
            if (ins.Member is PropertyInfo property && IsNumeric(property.PropertyType))
                index[IlAnalysis.StripGetterPrefix(property.Name)] = property;
        return index;
    }

    private static PropertyInfo? FindProperty(MethodInfo getter) =>
        PropertyOfGetter.GetOrAdd(getter, static g =>
        {
            var declaringType = g.DeclaringType;
            if (declaringType == null) return null;
            foreach (var property in declaringType.GetProperties(
                         BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static))
                if (property.GetMethod == g)
                    return property;

            return g.Name.StartsWith("get_", StringComparison.Ordinal)
                ? declaringType.GetProperty(g.Name.Substring(4),
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static)
                : null;
        });

    private static bool IsNumeric(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type == typeof(decimal) || type == typeof(int) || type == typeof(long) ||
               type == typeof(short) || type == typeof(byte) || type == typeof(sbyte) ||
               type == typeof(uint) || type == typeof(ulong) || type == typeof(float) ||
               type == typeof(double);
    }

    private static int OperandIndex(IlInstruction instruction) => instruction.Operand switch
    {
        byte b => b,
        ushort us => us,
        int i => i,
        _ => 0
    };

    private static StackValue LocalAt(StackValue[] locals, int index) =>
        index >= 0 && index < locals.Length ? locals[index] : StackValue.Unknown;

    private static void StoreLocal(StackValue[] locals, int index, StackValue value)
    {
        if (index >= 0 && index < locals.Length) locals[index] = value;
    }

    private static void Push(List<StackValue> stack, StackValue value) => stack.Add(value);

    private static StackValue Pop(List<StackValue> stack)
    {
        if (stack.Count == 0) return StackValue.Unknown;
        var value = stack[^1];
        stack.RemoveAt(stack.Count - 1);
        return value;
    }

    // ---- IL 解码 ----

    private static List<IlInstruction> Decode(MethodBase method)
    {
        var bytes = method.GetMethodBody()?.GetILAsByteArray();
        var result = new List<IlInstruction>();
        if (bytes == null) return result;

        var position = 0;
        while (position < bytes.Length)
        {
            var offset = position;
            var first = bytes[position++];
            var op = first == 0xFE ? TwoByte[bytes[position++]] : OneByte[first];

            object? operand = null;
            MemberInfo? member = null;
            int[]? targets = null;

            switch (op.OperandType)
            {
                case OperandType.InlineNone:
                    break;
                case OperandType.ShortInlineI:
                    operand = op == OpCodes.Ldc_I4_S ? (sbyte)bytes[position] : bytes[position];
                    position += 1;
                    break;
                case OperandType.InlineI:
                    operand = BitConverter.ToInt32(bytes, position);
                    position += 4;
                    break;
                case OperandType.InlineI8:
                    operand = BitConverter.ToInt64(bytes, position);
                    position += 8;
                    break;
                case OperandType.ShortInlineR:
                    operand = BitConverter.ToSingle(bytes, position);
                    position += 4;
                    break;
                case OperandType.InlineR:
                    operand = BitConverter.ToDouble(bytes, position);
                    position += 8;
                    break;
                case OperandType.ShortInlineVar:
                    operand = bytes[position];
                    position += 1;
                    break;
                case OperandType.InlineVar:
                    operand = BitConverter.ToUInt16(bytes, position);
                    position += 2;
                    break;
                case OperandType.InlineString:
                case OperandType.InlineSig:
                    operand = BitConverter.ToInt32(bytes, position);
                    position += 4;
                    break;
                case OperandType.InlineMethod:
                case OperandType.InlineField:
                case OperandType.InlineType:
                case OperandType.InlineTok:
                {
                    var token = BitConverter.ToInt32(bytes, position);
                    position += 4;
                    operand = token;
                    member = ResolveMember(method, token);
                    break;
                }
                case OperandType.InlineBrTarget:
                {
                    var delta = BitConverter.ToInt32(bytes, position);
                    position += 4;
                    targets = [position + delta];
                    break;
                }
                case OperandType.ShortInlineBrTarget:
                {
                    var delta = (sbyte)bytes[position];
                    position += 1;
                    targets = [position + delta];
                    break;
                }
                case OperandType.InlineSwitch:
                {
                    var count = BitConverter.ToInt32(bytes, position);
                    position += 4;
                    var deltas = new int[count];
                    for (var i = 0; i < count; i++)
                    {
                        deltas[i] = BitConverter.ToInt32(bytes, position);
                        position += 4;
                    }

                    var baseOffset = position;
                    targets = deltas.Select(d => baseOffset + d).ToArray();
                    break;
                }
                default:
                    position += 4;
                    break;
            }

            result.Add(new IlInstruction
            {
                Offset = offset,
                Op = op,
                Operand = operand,
                Member = member,
                Targets = targets
            });
        }

        return result;
    }

    private static MemberInfo? ResolveMember(MethodBase context, int token)
    {
        try
        {
            var typeArguments = context.DeclaringType is { IsGenericType: true } declaringType
                ? declaringType.GetGenericArguments()
                : null;
            var methodArguments = context is MethodInfo { IsGenericMethod: true } methodInfo
                ? methodInfo.GetGenericArguments()
                : null;
            return context.Module.ResolveMember(token, typeArguments, methodArguments);
        }
        catch
        {
            return null;
        }
    }

    private sealed class IlInstruction
    {
        public int Offset;
        public OpCode Op;
        public object? Operand;
        public MemberInfo? Member;
        public int[]? Targets;
    }

    private readonly struct StackValue
    {
        public readonly bool IsConst;
        public readonly decimal Constant;
        public readonly MemberInfo? Member;
        public readonly bool Negated;

        private StackValue(bool isConst, decimal constant, MemberInfo? member, bool negated = false)
        {
            IsConst = isConst;
            Constant = constant;
            Member = member;
            Negated = negated;
        }

        public static readonly StackValue Unknown = default;

        public static StackValue OfConst(decimal value) => new(true, value, null);

        public static StackValue OfMember(MemberInfo member) => new(false, 0m, member);

        public StackValue WithNegated(bool negated) => new(IsConst, Constant, Member, negated);
    }
}
