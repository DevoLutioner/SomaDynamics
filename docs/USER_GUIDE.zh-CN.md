# Soma Dynamics 2.3.0.21 使用教程

本文适用于 Koikatu / Koikatsu Party（KK）与 Koikatsu Sunshine（KKS）的 BepInEx 5 环境，
以及 CharaStudio 中使用 MMD Director 的场景。安装包须与游戏匹配。
Soma Dynamics 管理角色形体物理；配套的
MMD DynamicBone Stabilizer 专门稳定 MMD 播放时的头发、衣摆、饰品和裙骨碰撞。

### 切换面板语言

按 `Insert` 打开面板，点击标题栏中缩放按钮左侧的当前语言，选择 **简体中文 / 日本語 / 한국어 / English**。首次使用默认为简体中文。选择会保存在本机 BepInEx 配置的 `[Panel]` 下，重启后仍生效。切换语言保留角色名、预设文件名和卡内参数。

### 使用 KKPE、KKSPE 和 ABMX 改骨

2.3.0.20 起，编辑上臂或大腿时可以保留 Soma 物理。编辑器记录还原值时会排除 Soma 当前施加的位移与旋转。旧场景中已经保存的偏移无法自动区分，请先保留副本，必要时对照改骨前的场景校正。

## 1. 两个插件分别负责什么

| 插件 | 作用范围 | 是否需要界面 |
| --- | --- | --- |
| Soma Dynamics | 大腿、手臂、腹部、胸部、臀部的形体物理 | 按 `Insert` 打开 |
| MMD DynamicBone Stabilizer | MMD 中的头发、衣摆、饰品、Unity Cloth 和 KKPE 裙骨碰撞 | 不需要，自动工作 |

两者可以同时安装，职责不会重复。Soma Dynamics 即使不使用 MMD 也能工作；稳定器只在
检测到 MMD Director 正在控制角色时介入，停止播放后会恢复临时调整。

## 2. 安装前检查

开始前请确认：

1. 已安装 BepInEx 5，并能正常进入游戏或 CharaStudio。
2. 使用 MMD 稳定器时，已安装 MMD Director 及其自带的 CharaAnime 2.8 或更高版本。
3. 完全关闭 `Koikatu.exe` / `KoikatsuSunshine.exe` 与 `CharaStudio.exe`。游戏运行时不要覆盖 DLL。
4. 检查 `BepInEx/plugins` 中是否存在旧版 FPC 或 BPC。一个插件只能保留一个以
   `.dll` 结尾的活动副本。

建议先备份整个 `BepInEx/plugins` 和 `BepInEx/config`。角色卡本身无需修改。

## 3. BPC 会不会冲突

会产生功能冲突，建议在安装 Soma Dynamics 前停用。

Soma Dynamics 已接管胸部和臀部的原生 `DynamicBone_Ver02` 参数，并包含原 BPC 的状态
管理能力。若 BPC 仍在运行，两个插件会在角色加载、换装、体型刷新或切换坐标时写入同一组
胸臀参数。它不一定造成启动崩溃，但可能出现以下问题：

- UI 数值与实际效果不一致；
- 换装后参数被另一个插件覆盖；
- 胸部碰撞后持续抖动；
- 不同坐标或裸身/胸罩/上衣状态的效果来回变化。

### 需要停用的旧插件

在 `BepInEx/plugins` 及其子目录中查找并停用：

- `BreastPhysicsController.dll`
- `BpcAutoDefault.dll`
- `DisableHipDynamicBones.dll`

推荐的可恢复停用方式是把扩展名改成 `.disabled`，例如：

```text
BreastPhysicsController.dll → BreastPhysicsController.disabled
BpcAutoDefault.dll          → BpcAutoDefault.disabled
DisableHipDynamicBones.dll  → DisableHipDynamicBones.disabled
```

也可以将 DLL 移到 `BepInEx/plugins` 之外的备份目录。不要同时保留改名后的文件和另一份活动
DLL。如果这些文件已经是 `.disabled`，无需继续处理。

### 不需要删除的内容

以下内容可以保留，便于以后回滚：

- `BepInEx/config/com.snw.bepinex.breastphysicscontroller.cfg`
- `BepInEx/config/codex.koikatumanager.bpcautodefault.cfg`
- `BreastPhysicsController/Presets` 中的 XML 预设
- 角色卡、场景和卡片中的旧 BPC 扩展数据

这些文件在 BPC DLL 停用后不会执行。Soma Dynamics 使用自己的 GUID 保存数据，不会破坏
旧 BPC 卡片字段。

## 4. 安装方法

### 从旧版升级

只需覆盖对应游戏的 Soma DLL，原有配置、人物卡和个人 XML 预设可以保留。使用过带 SoftFlesh（SF）的集成版时，请留意以下变化。

- 「接触与服装」和「原版工具」已移除。Soma 不再处理身体或面部的表面接触、衣物跟随和 SF 时间轴轨道。
- Soma 角色卡内已有的接触字段会保留，调整物理和使用同卡联动不会复制这些字段。依赖旧版接触效果的场景建议保留原件，另存副本。
- 此包只包含 Soma。独立安装的其他插件和对应配置请按需保留。

### 先选择匹配游戏的安装包

| 游戏 | Soma Dynamics 2.3.0.21 安装包 | 依赖 |
| --- | --- | --- |
| Koikatu / Koikatsu Party（KK） | `SomaDynamics_2.3.0.21.zip` | `KKAPI.dll`、`KK_BepisPlugins/ExtensibleSaveFormat.dll` |
| Koikatsu Sunshine（KKS） | `SomaDynamics_KKS_2.3.0.21.zip` | `KKSAPI.dll`、`KKS_BepisPlugins/KKS_ExtensibleSaveFormat.dll` |

两版的 DLL 都叫 `ThighPhysicsController.dll`，沿用同一插件 GUID 与卡片扩展数据格式。
请按 ZIP 文件名选择；将 KK 的 ZIP 或 DLL 改名为 KKS 不能使其在 KKS 加载。

### 安装 Soma Dynamics

1. 从 [发布页](https://github.com/DevoLutioner/SomaDynamics/releases) 下载对应游戏的 ZIP。
2. 打开压缩包，确认最外层直接包含 `BepInEx` 文件夹。
3. 将 `BepInEx` 合并到对应游戏根目录，也就是包含 `Koikatu.exe` 或
   `KoikatsuSunshine.exe` 以及 `CharaStudio.exe` 的目录。
4. 同意覆盖旧版本文件。

安装完成后应存在：

```text
BepInEx/plugins/ThighPhysicsController/ThighPhysicsController.dll
```

`ThighPhysicsController.dll` 是为兼容旧卡保留的内部文件名，界面显示名仍是
Soma Dynamics。

### MMD 配套

使用 MMD 时，可另行安装与游戏匹配的 MMD DynamicBone Stabilizer；Soma 独立包不包含
该插件。安装后应存在 `BepInEx/plugins/MmdDynamicBoneStabilizer/MmdDynamicBoneStabilizer.dll`。
只需要稳定 MMD 的头发或裙摆时，也可以只安装稳定器。

## 5. 第一次启动

1. 启动游戏或 CharaStudio，并加载一个角色。
2. 按 `Insert` 打开 Soma Dynamics。按住右下角「调整大小」可调宽高，拖标题栏可移动面板。松手后会保存尺寸，切换页面或重启游戏后继续沿用。
3. 在「常用调节」直接点击「中 · 律动」，再点要微调的部位。「高级调节」提供逐骨控制，「设置与文件」提供全身联调、默认值、Timeline 和 XML。
4. 普通摆姿或日常动画可为大腿、手臂和腹部选择 `Spring`；MMD 舞蹈可按部位选择
   `Chain`。三个部位可以自由组合。
5. 播放一次 MMD，观察头发和裙摆。MMD 稳定器无需打开界面。

### 面板缩放与同卡联动

面板会随窗口分辨率缩放，1080p 默认 100%，1440p 默认 133%，4K 默认 200%。标题栏的加减号可以手动调整，点击百分比返回自动模式。

Studio 默认优先显示女性角色。点击当前角色名可切换人物。同卡副本默认只同步本次修改的身体物理参数，服装和姿势各自独立。需要分别调整时，先取消「同卡联动」。点击「统一数值」会一次性把当前角色五个部位的物理参数复制给所有同卡副本。调整后保存场景即可。

在「大腿」页点击「校准腿部」可以重置双腿的物理偏移与惯性，保留当前动作和参数。「自动校准姿态（全局）」会在更换角色或动作时重置旧的物理状态。关闭后仍保留逐帧姿势跟随与屈膝保护。

### 检查加载情况

启动日志位于 `BepInEx/LogOutput.log`。正常加载时可搜索：

```text
Loading [Soma Dynamics 2.3.0.21]
Loading [MMD DynamicBone Stabilizer 1.2.1]
MMD DynamicBone stabilization active
```

最后一条只会在 MMD 实际控制角色时出现。

## 6. 三档预设怎么选

| 档位 | 适合场景 | 特点 |
| --- | --- | --- |
| 低 · 轻舞 | 慢歌、短动作 | 胸臀、大腿有轻摆，小腿接近原动作 |
| 中 · 律动 | 日常舞曲 | 胯部和大腿带动重心转移，腹部跟拍 |
| 高 · 强拍 | 快速转身、重拍 | 加强臀部与大腿，压低小腿；裸身、内衣、上衣分别设定胸部响应 |

三档保留当前部位开关、求解模式和手动轴向选择。高档胸部的动作响应在裸身、内衣、上衣下分别为 1.62、1.55、1.48。衣服模型和胸部蒙皮各有差异，贴身上衣可以在「胸部」单独下调响应。旧版自定义搭配仍可从 XML 载入。

预设不会锁定求解模式。选择中档后仍可把大腿改成 Chain、手臂改成 Spring，或使用任何
其他组合。预设会同时准备 Spring 与 Chain 的对应参数，因此切换后不会回到另一套旧数值。

三档预设会同时调整五个部位。只想加强小腹时，直接点「常用调节 → 腹部」，确认「启用腹部物理」已勾选。播放同一段舞步，调高「动作响应」看换重心时的摆动，再用「摆动强度」调整整体幅度。

## 7. 三个基础参数

### 摆动强度 Swing

大腿、手臂和腹部的强度直接缩放最终骨骼形变。0 回到动画姿态，1 为参考强度，达到部位安全上限后摆幅会受限。胸臀的强度调整游戏原生碰撞链的松紧。

### 柔顺度 Softness

柔顺度同时调整阻尼、弹性、刚度、惯性和回弹速度。手动改过其中某项后，面板会标出「逐项自定义」，滑块位置按当前惯性估算。

### 动作响应 Motion response

大腿的动作响应调节落脚、换重心和急停时的弹动。动作停在同一姿态后，大腿仍会越过原位再收稳。胸部末端也会随停拍回摆。大腿、手臂和腹部在 0 时保留重力，0.2 对应高级参数的动作增益 1。腹部过滤快速交替的微动，并把增强区的摆幅限制在这根短骨的局部行程内。
胸臀独立缩放动作输入，0.5 对应原生链的参考增益。调高响应会加强跟拍的摆动，同时保留当前的逐骨阻尼和回弹速度。逐骨覆盖开启时也可使用动作响应。

调整舞蹈时，可以先循环一次转身接停拍。要让转身更明显，调该部位的「动作响应」。若胸部停拍后仍有多次余震，打开胸部高级页，从当前生效值开始逐骨编辑，调高阻尼。

## 8. Spring 与 Chain

- `Spring`：适合普通动画、摆姿和较小动作，回弹直接，容易理解。
- `Chain`：适合连续舞蹈和明显的骨骼旋转，能表现沿骨链传递的滞后。

模式是按部位保存的，不是全身锁定。胸部和臀部始终使用游戏原生 DynamicBone 碰撞链，
不会显示实验性 Spring。

展开面板顶部的 Timeline 可选择 `关闭 / 手动 / 自动`。

- `手动`：播放 Timeline 期间所有 Chain 部位临时运行 Spring，暂停或停止后自动恢复原
  Chain（即旧版的开关行为）。
- `自动`：只有 Timeline 实际驱动（NodesConstraints 约束命中）的角色临时切换，其他
  角色保持 Chain。
- 可在 F1 插件列表给 `Timeline spring fallback hotkey` 设置自定义快捷键，播放中一键
  翻转总开关。

该选项是全局运行兼容选项，不会改写角色卡或 XML 中保存的模式；普通场景无需开启。

## 9. 保存、复位和高级参数

- 大腿页的「小腿幅度」直接调当前求解模式的 Leg02 倍率。滑块在低值区更精细，也可以直接输入数值。
- 参数实时生效，并随角色卡保存。胸臀高级页显示当前实际使用的系数。点击「从当前生效值开始逐骨编辑」会将这些系数复制到逐骨覆盖，编辑一项时其余骨骼维持当前数值。
- XML v5 保存五个部位的开关、模式、逐骨参数、Chain 旋转倍率，以及七套坐标的胸部穿着状态。旧 XML 仍可导入。
- 配置文件区支持一键操作：`保存当前设置 Save` 直接写入预设目录；`应用所选 Apply`
  立即套用；`设为默认` 后，所有没有卡数据的角色加载时自动套用该预设——角色很多、
  共用一套身体参数时只需调整一次。
- 「默认值 Defaults」区提供五部位默认启用开关：只对新角色生效；勾选
  `应用到所有角色` 后全局覆盖（例如腹部偏瘦、不需要晃动时可全局默认关闭腹部）。
  勾选全局覆盖后，面板中的默认开关变化也会立即应用到已加载角色。
- 「男性角色默认关闭 / Disable males by default」默认勾选。男性套卡时关闭 Soma 的大腿、手臂、
  腹部、胸部及臀部，优先于卡片启用状态、会话记忆、`Force enable` 和全局部位开关。
  配置项是 `[Defaults] Disable male characters by default = true`，女性行为不受影响。
  需要时仍可在男性的部位面板手动开启，换装保留该选择，重新载入角色卡恢复默认关闭。
  开启此全局开关会关闭已加载男性的 Soma 部位；取消它不自动开启现有角色。
- `恢复推荐基线 Reset` 只复位当前部位。
- `恢复姿态 Restore pose` 只清除当前形变和速度，不改参数。
- 从 1.0.2.4 起，Studio/Timeline 换角色、换服装、切换或重播动作时只撤销 Soma 自身
  形变；Chain 会让出载入期并在当前姿势连续稳定两帧后采纳新基准（最多等待 12 帧），
  不再把角色强制拉回角色卡初始姿势。Timeline 持续写入的连续关键帧会成为 Chain 的实时
  基准，Soma 继续叠加物理；形体骨局部跳变或角色整体位移超过 8 cm、旋转超过 35° 时
  才清零整链一帧，避免 Timeline 瞬移把小腿和手臂拉坏。

高级页面向需要逐骨调节的用户。日常使用通常只需要三档预设和三个基础参数。若必须调整
Amp、轴向、Damping 或 Inert，建议一次只改一个值，并保留 XML 备份。

## 10. MMD 防抖插件的工作范围

MMD DynamicBone Stabilizer 会持续检测角色根节点、腰部和头部运动；即使没有播放 MMD，
普通 Studio 动作、拖动角色或其他插件驱动的运动也会触发稳定。播放 MMD 时，它还会在
MMD 写完角色姿势后再计算头发、衣服和饰品物理，并在切歌或拖动进度时清除陈旧速度。
它也会识别 Unity Cloth，以及裙骨使用的 KKPE 球形碰撞体；运动停止后会保留低开销的
稳定状态，角色卸载或插件关闭时恢复临时参数。

默认配置已经按零调参设计。配置文件首次启动后生成在：

```text
BepInEx/config/codex.koikatu.mmddynamicbonestabilizer.cfg
```

除非某个特殊动作仍在切换瞬间爆甩，否则不建议修改 Seek 阈值或裙骨碰撞缩放。

## 11. 兼容性速查

| 插件或系统 | 是否可共存 | 说明 |
| --- | --- | --- |
| MMD Director / CharaAnime | 是 | 稳定器的运行依赖 |
| KK_Fix_DynamicBones | 是 | 稳定器只补充 MMD 手动物理时序 |
| KKPE | 是 | 支持其裙骨球形碰撞体；仍应避免不合理的超大碰撞球 |
| Dynamic Bone Editor | 是 | 可以编辑链，但不要在播放时持续覆盖同一参数 |
| Cloth Colliders Support | 是 | 与 Unity Cloth 稳定逻辑职责不同 |
| BreastPhysicsController | 不建议 | 与 Soma Dynamics 同时写胸臀链 |
| BPC Auto Default | 不建议 | 会在加载时再次覆盖胸臀参数 |
| DisableHipDynamicBones | 不建议 | 会阻止 Soma Dynamics 管理臀部原生链 |
| PushUp / 胸托 | 是 | 1.0.3.6 起先暂停 Soma 肢体输出，等待游戏胸型稳定后重采体型基准并单独恢复胸链；不再把滑条刷新传给手臂/腹部 |
| 旧版 FPC / ThighPhysicsController | 不可重复 | 只保留最新 DLL |

## 12. 常见问题

### 按 Insert 没有界面

先确认角色已经加载，然后检查 `LogOutput.log` 是否出现 Soma Dynamics 的加载行。若完全
没有，通常是 ZIP 解压层级错误、DLL 仍在双层目录，或同时存在多个旧 DLL。

### KKS 提示脚本无法实例化

若日志出现 `ThighPhysicsController.ThighPhysicsControllerPlugin could not be instantiated`
或相近提示，先确认安装的是 `SomaDynamics_KKS_2.3.0.21.zip`。原 1.0.3.10 发行中的
`SomaDynamics_1.0.3.10.zip` 是 KK 构建，误装到 KKS 会触发此问题（Issue #15）。

关闭 KKS 和 Studio，用 KKS 包覆盖同路径 DLL，并确认 `KKSAPI.dll` 与
`KKS_BepisPlugins/KKS_ExtensibleSaveFormat.dll` 已安装。再次启动后，检查日志是否出现
`Soma Dynamics initialized` 和 `Native breast and Studio pose-change patches installed`。
两版共用文件名，切勿同时保留两个活动 DLL。

### 中档与高档看起来接近

确认当前部位是否启用、选择的是 Spring 还是 Chain，并观察动作本身是否足够激发物理。
MMD 旋转与方向轴拖动的输入不同，静态拖动不能完全代表舞蹈效果。

### 大腿变形或塌陷

先点击「校准腿部」。如需重设参数，请点击「重设本部位」后再选择预设。高档已经为 Thigh02 提供独立安全值；若
导入了旧 XML，请检查逐骨 Amp 是否覆盖了预设。

### 换装后胸部没有动作响应

在「胸部」确认参数接管已开启。动作响应为零时，点击「恢复本套中档响应」只恢复当前穿着状态，其他状态保留原值。

### 胸部碰撞后抖动

确认 BPC 三个旧插件均已停用，不要让另一个工具在播放时反复重设胸部 DynamicBone。
随后恢复胸部推荐基线，并从中档开始测试。

### 裙摆仍然抖动

确认日志中 `MMD DynamicBone stabilization active` 后的 `skirtChains` 和
`skirtSpheres` 大于零。若只在特定角色发生，检查 KKPE 裙摆碰撞球是否过大、互相重叠，
或深度穿入裙骨。稳定器可以降低反复穿入/推出，但无法让错误碰撞体尺寸变得合理。

### 头发稳定但衣服仍抖

衣服可能使用 Unity Cloth 而不是 DynamicBone。保持稳定器的 `Stabilize Unity Cloth` 开启，
并在切换歌曲后重新观察。如果只有一件服装异常，优先检查该服装自己的 Cloth 和碰撞设置。

## 13. 升级、卸载与回滚

升级时关闭游戏，直接覆盖同路径 DLL。不要把新 DLL 改名后与旧 DLL 一起放在
`BepInEx/plugins` 内。

卸载 Soma Dynamics：

1. 关闭游戏和 Studio。
2. 删除或移走
   `BepInEx/plugins/ThighPhysicsController/ThighPhysicsController.dll`。
3. 配置和预设可以保留；若要彻底清理，再删除对应配置文件与插件目录。

卸载 MMD 稳定器：删除或移走
`BepInEx/plugins/MmdDynamicBoneStabilizer/MmdDynamicBoneStabilizer.dll`。它不写角色卡，
卸载后无需迁移数据。

若要恢复 BPC，必须先停用 Soma Dynamics，再把三个 `.disabled` 文件按需改回 `.dll`。
不要让 Soma Dynamics 与 BPC 同时恢复运行。

## 14. 推荐的首次测试顺序

1. 关闭 BPC，安装匹配游戏的 Soma 包；使用 MMD 时再安装对应的稳定器。
2. 加载角色，选择 `中`，先播放没有碰撞的普通动作。
3. 测试胸部和臀部碰撞，确认没有持续振荡。
4. 播放常用 MMD，观察大腿、手臂和腹部。
5. 再观察头发、衣摆及裙骨碰撞。
6. 只有确认中档稳定后才切换到高档。
7. 保存满意的角色卡，并导出一份 XML 作为可恢复预设。

项目主页：

- Soma Dynamics: <https://github.com/DevoLutioner/SomaDynamics>
- MMD DynamicBone Stabilizer: <https://github.com/DevoLutioner/MmdDynamicBoneStabilizer>
