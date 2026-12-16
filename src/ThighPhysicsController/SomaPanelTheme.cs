using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ThighPhysicsController;

internal static class SomaPanelText
{
    private static readonly Dictionary<string, string> Help = new Dictionary<string, string>
    {
        { "常用调节", "为当前角色选择部位，调节摆动强度、柔顺度和动作响应。" },
        { "高级调节", "直接调节当前部位的求解器和各段骨骼。数值与常用调节共用。" },
        { "设置与文件", "全身联调、载入默认值、时间轴兼容和 XML 配置文件。" },
        { "全身联调", "同时设置当前角色的大腿、手臂、腹部、胸部和臀部。" },
        { "默认值", "设置角色载入时各部位的启用状态，作用于全局。" },
        { "时间轴", "设置播放 Timeline 时的链式骨骼兼容策略。" },
        { "预设文件", "导入、保存或导出当前角色的身体部位参数。" },
        { "大腿", "编辑左右大腿及小腿的摆动。" }, { "手臂", "编辑左右手臂的物理响应。" },
        { "腹部", "编辑腰腹骨骼的位移与回弹。" }, { "胸部", "编辑当前穿着状态的原生胸部物理。" },
        { "臀部", "编辑原生臀部碰撞链的响应。" },
        { "调整大小", "拖动右下角调整窗口宽高，松开后记住大小。字体大小在标题栏调节。" },
        { "关闭", "隐藏面板，保留已生效的设置。" },
        { "低 · 轻舞", "为当前角色的五个部位应用较稳的舞蹈参数，保留各部位的求解模式。" },
        { "中 · 律动", "为当前角色的五个部位应用中等舞蹈参数，保留各部位的求解模式。" },
        { "高 · 强拍", "为当前角色的五个部位应用较强的舞蹈响应，保留各部位的求解模式。" },
        { "弹簧", "依据动作加速度产生位移，再以弹簧回到当前动画姿态。" },
        { "链式", "相邻骨节在长度、回弹和刚度约束下逐段跟随动作。" },
        { "全部弹簧", "将大腿、手臂和腹部都切换为弹簧模式。胸部和臀部使用游戏原生链。" },
        { "全部链式", "将大腿、手臂和腹部都切换为链式模式。胸部和臀部使用游戏原生链。" },
        { "摆动强度", "控制整体摆动幅度。数值越高，动作引起的形变越明显。" },
        { "柔顺度", "联动惯性及回弹参数。数值越高，跟随动作时越柔软。" },
        { "柔顺度＊", "已有自定义骨骼参数。这里按当前惯性估算。调整后使用推荐映射。" },
        { "动作响应", "控制身体运动传入物理的强弱。调高后，启动、急停和转向更明显。" },
        { "小腿幅度", "大腿物理传给小腿骨的位移倍率，0 关闭这段位移，1 为基础幅度。" },
        { "动作增益", "动作输入倍率。1 为基础输入，较大的值会放大加速与转向的影响。" },
        { "权重", "调节运动驱动力的比重。数值越高，相同动作产生的响应越大。" },
        { "重力偏移", "控制持续竖直偏移。正值向下，负值向上，0 取消该偏移。" },
        { "原生重力", "写入游戏原生动态骨的重力分量。可直接输入小数精调。" },
        { "阻尼", "控制运动衰减。数值越高，余振越快停下。" },
        { "弹性", "控制骨骼向目标姿态恢复的力度。数值越高，回拉越强。" },
        { "刚度", "限制骨骼偏离动画姿态的程度。数值越高，越接近原姿态。" },
        { "惯性", "调节角色移动传给这段骨骼的惯性响应。" },
        { "回弹速度", "求解器的回弹速度系数。增大后响应更快，数值采用相对刻度。" },
        { "输入跟随", "每步采入新动作的比例。接近 1 时更直接，较小时更平滑。" },
        { "位移倍率", "此骨骼位移的乘数，1 为基础值，0 关闭其位移。" },
        { "朝向倍率", "固定锚点朝向下一段骨骼时的瞄准倍率。" },
        { "旋转倍率", "此骨骼旋转幅度的乘数，1 为基础值，0 关闭此项旋转。" },
        { "朝向下一骨", "使本骨骼的方向跟随下一段骨骼的位置。" },
        { "轴向倍率", "沿当前骨骼局部坐标轴缩放位移。1 为原幅度，0 抑制该方向。" },
        { "参与旋转计算", "控制该节原生动态骨是否计算旋转。" },
        { "校准腿部", "仅清除当前角色双腿的物理偏移和惯性，跟随当前姿势重新起算。保留 IK、FK 和所有参数。" },
        { "自动校准姿态（全局）", "切换角色或动作时重置物理状态，腿部方向突变时清除旧惯性。关闭后仍会跟随当前姿势并限制深屈膝形变。" },
        { "恢复姿态", "清除当前物理形变，让角色回到动画姿态并继续运算。" },
        { "重设本部位", "用内置推荐参数重设当前部位，并清除当下的形变。" },
        { "使用推荐映射", "结束逐骨覆盖，重新由强度和柔顺度推导各骨骼参数。" },
        { "编辑生效骨骼值", "复制当前实际生效的推荐值，再逐骨编辑。" },
        { "复制到全部胸部状态", "将当前穿着状态的胸部参数复制到其余胸部状态。" },
        { "保存当前", "以输入的名称将当前角色的身体部位参数保存到预设目录。" },
        { "应用所选", "从列表所选 XML 载入身体部位参数，并应用到当前角色。" },
        { "打开文件…", "从其他文件夹打开 XML 预设，并应用到当前角色。" },
        { "设为默认", "将所选 XML 设为无角色卡参数时使用的默认预设。" },
        { "清除默认", "清除默认预设选择，保留磁盘上的 XML 文件。" },
        { "另存为…", "选择目录和文件名，导出当前角色的身体部位参数。" },
        { "手动", "播放时间轴期间，使用链式的自定义部位暂时改用弹簧。" },
        { "自动", "只为时间轴通过节点约束实际驱动的角色临时切换弹簧。" },
        { "默认启用大腿", "设定大腿的默认启用状态。覆盖全部角色时也会套用此值。" },
        { "默认启用手臂", "设定手臂的默认启用状态。覆盖全部角色时也会套用此值。" },
        { "默认启用腹部", "设定腹部的默认启用状态。覆盖全部角色时也会套用此值。" },
        { "默认启用胸部", "设定胸部的默认启用状态。覆盖全部角色时也会套用此值。" },
        { "默认启用臀部", "设定臀部的默认启用状态。覆盖全部角色时也会套用此值。" },
        { "男性角色默认关闭", "男性初次载入时关闭各部位，仍可手动开启。" },
        { "覆盖全部角色的部位开关", "立即将这里的部位开关应用到已载入角色，并覆盖以后载入卡上的部位开关。" }
    };
    private static readonly Dictionary<string, GUIContent> Labels = new Dictionary<string, GUIContent>();

    private sealed class NumericLabel
    {
        internal float Minimum, Maximum;
        internal GUIContent Content;
    }

    private static readonly Dictionary<string, List<NumericLabel>> NumericLabels =
        new Dictionary<string, List<NumericLabel>>();

    internal static GUIContent Numeric(string label, string helpKey, float min, float max)
    {
        string key = helpKey ?? label;
        if (!NumericLabels.TryGetValue(key, out var ranges))
            NumericLabels.Add(key, ranges = new List<NumericLabel>());
        foreach (var range in ranges)
            if (range.Minimum == min && range.Maximum == max && range.Content.text == label)
                return range.Content;
        string limits = min.ToString("0.########", CultureInfo.InvariantCulture) + " 至 " +
            max.ToString("0.########", CultureInfo.InvariantCulture);
        var content = new GUIContent(label, Label(key).tooltip + " 范围 " + limits + "。");
        ranges.Add(new NumericLabel { Minimum = min, Maximum = max, Content = content });
        return content;
    }

    internal static GUIContent Label(string text)
    {
        if (!Labels.TryGetValue(text, out GUIContent content))
        {
            Help.TryGetValue(text, out string help);
            content = new GUIContent(text, help ?? "");
            Labels.Add(text, content);
        }
        return content;
    }
}
