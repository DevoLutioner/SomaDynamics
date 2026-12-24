# Soma Dynamics｜形体动力学控制器 v2.3.0.21

Soma Dynamics 是 Koikatu / Koikatsu Party（KK）与 Koikatsu Sunshine（KKS）的统一形体
物理控制器，分别提供匹配游戏的安装包，管理大腿、手臂、腹部、胸部和臀部。
界面以少量感知参数为主，同时保留逐骨高级调节。

内部 GUID、DLL、安装目录和角色卡数据键继续沿用 `ThighPhysicsController`，以兼容旧卡、
配置和现有安装。

大腿、手臂和腹部现在以固定 60 Hz 积分。强度 0 清除这三个部位的摆动；动作响应 0 保留重力。胸臀继续使用游戏原生碰撞链，可在高级面板查看并接管实际骨骼系数。

## 2.3.0.21 更新

- 按 `Insert` 打开面板，点击标题栏的语言按钮，可切换 **简体中文 / 日本語 / 한국어 / English**。选择自动保存在本机，未载入角色时也可更改。
- 面板背景使用液态玻璃效果。独立版在窗口打开时使用 GPU 高斯模糊，安装了 StudioUIBus 与 StudioDesign 并启用共享玻璃时跟随总线。
- 修复 [#22](https://github.com/DevoLutioner/SomaDynamics/issues/22)。在 CharaStudio 拖动乳头滑条或播放对应的 Timeline 关键帧时，四肢和腹部不会因反复刷新体型而累积物理偏移。同步刷新及暂停期间的刷新也受保护。

## 2.3.0.20 更新

- 修复 KKPE / KKSPE 反复编辑、还原上臂和大腿骨骼时的旋转累积。ABMX 保存原值时也会排除 Soma 产生的位置和旋转偏移。
- Spring 和 Chain 在切换、重置、关闭时保留当前有效的四肢姿态，包括单轴微调。
- 更新可预防新的累积。旧场景中已经写入的偏移需要对照原始姿态检查。

## 2.3.0.19 更新

- KK 和 KKS 均只安装 Soma。移除集成版的 SoftFlesh（SF）接触求解、衣物跟随、原版工具和相关 Timeline 轨道。旧卡中的接触字段保留，Soma 不再执行这些设置。独立插件请单独管理。
- Studio 优先选择女性角色。载入同一张卡的多个副本时，默认联动本次改动的身体物理参数。取消「同卡联动」可单独调节，点击「统一数值」可一次同步五个部位。
- 大腿链式回弹更平滑，屈膝时跟随当前姿势。点击「校准腿部」可清除双腿的物理偏移和速度，保留 IK、FK 和已调参数。
- 胸部与臀部可以独立接管和恢复。换装后如果胸部动作响应为零，可单独恢复当前穿着状态的中档响应。

按 `Insert` 打开面板。标题栏的加减号调整字号和控件大小，点击百分比恢复自动缩放。拖动右下角「调整大小」可以改变窗口宽高。首页提供三档舞蹈预设，大腿页可直接调节小腿幅度。历史测试数据见 [MMD 实机验证](docs/MMD-VALIDATION.zh-CN.md)。

## 1.0 至 1.0.3.10 修复总览

| 版本 | 用户可见修复 |
| --- | --- |
| 1.0.3.10 | 新增默认开启的“男性角色默认关闭”：男性套卡不自动启用五部位；可手动开启，换装保留选择，重新载入卡片恢复默认。2026-11-08 补充 KKS 专用构建，修复误用 KK 构建导致的工作室实例化失败（#15）。 |
| 1.0.3.9 | 对 BP 等外部 DynamicBone 驱动的重叠链让权，避免 Spring/Chain 和复位覆盖外部状态；缓存骨骼查找并限制缺骨重试。实机验收见验证记录。 |
| 1.0.3.8 | 升级 Chain 低频回弹曲线并提高默认 Thigh 弹性；不增加粒子循环开销，恢复更明显的摆动响应。 |
| 1.0.0.0 | 正式统一大腿、手臂、腹部、胸部与臀部管理；胸臀改为安全接管游戏原生碰撞链，移除会重复解算的实验 Spring。 |
| 1.0.1.0 | Studio 换角色、换动作时自动重置 Soma 运行状态，减少手动恢复姿态；关闭诊断后不再保留采样开销。 |
| 1.0.2.0 | Timeline 载入场景时不再把角色强制拉回卡片初始姿势；修复 Chain 使用旧旋转基准造成的大腿扭曲。 |
| 1.0.2.1 | 接入 Timeline/Studio 场景载入、导入和清空事件；修复外部骨骼写入后手臂自动旋转。 |
| 1.0.2.2 | 每帧剥离 Soma 自己上一帧的 Chain 输出，切断父子骨反馈；修复暂停或静止时大腿慢慢变形。 |
| 1.0.2.3 | Timeline 连续关键帧成为实时 Chain 基准，恢复播放时的弹性与惯性；不再用“关闭物理”回避形变。 |
| 1.0.2.4 | 检测角色整体的世界空间瞬移/大旋转并整链安全重锚；修复 Timeline 大位移时小腿和手臂严重拉伸变形。 |
| 1.0.2.7 | 面板新增按需 Timeline 安全弹簧开关；播放时 Chain 临时使用 Spring，暂停/停止自动恢复，不改角色卡模式。 |
| 1.0.3.0 | 预设一键保存/应用与默认预设自动套用；五部位默认启用开关（可全局覆盖）；Timeline 弹簧三档（关闭/手动/自动）与自定义快捷键。 |
| 1.0.3.1 | 默认开关修复（不再被 Force enable 覆盖）+ 中档 Thigh02 封顶；弹簧旋转采纳（自由H 不再扭曲）；检测到自由H 自动全部位切弹簧、退出恢复；面板一键【全部弹簧/全部链式】。 |
| 1.0.3.2 | 修复 1.0.3.1 自由H兜底检测在普通场景每帧执行全场景对象扫描造成的严重掉帧；改为场景加载/切换后仅扫描一次并缓存。 |
| 1.0.3.3 | 内置高档精确采用 MyPreset1；兼容 PushUp 胸型重算，并在体型刷新后重建 Soma 基准，修复拖动滑条导致四肢/身体变形。 |
| 1.0.3.4 | 修正 PushUp 协调：不再重采手臂/腹部，也不再用 setPtn 撤回胸型；只原位回写胸链物理字段。 |
| 1.0.3.5 | 按反编译的 BPC 提交流程补回胸链 ReSetup，并在 PushUp 写完整组胸型后只提交胸部基准。 |
| 1.0.3.6 | PushUp 体型刷新改为稳定两帧后重采，物理暂停期间不再误驱动手臂/小腹；延迟胸臀刷新与全身求解器彻底分离；腹部 Chain 增加 2 cm 基准与 4.5 cm 最终位移硬保护。 |
| 1.0.3.7 | 修复 Maker 反复点击 underwear 半脱预览后，Spring/Chain 外部姿态未重采导致腿部逐渐变成罗圈腿的问题。 |

完整逐项记录见 [`CHANGELOG.md`](CHANGELOG.md)。

## 物理结构

- 大腿、手臂、腹部：使用 Soma Dynamics 的 `Spring` 或 `Chain`，三个部位可自由组合。
- 同一侧链有骨骼已由外部 `DynamicBone` 驱动时，该侧交给外部物理，Soma 的复位也会保留它；未冲突部位继续使用 Soma。重新载入角色时重新识别归属。
- 胸部、臀部：使用游戏原生 `DynamicBone_Ver02` 碰撞链，由插件统一管理参数。
- 胸臀实验性独立 Spring 已根据实机结果完整移除；不会隐藏入口、保留双解算或写入无效字段。
- 胸臀实时应用不调用 `SetWeight` 或直接重置粒子位置；PushUp 体型先由游戏完成骨架刷新，
  稳定后再单独重套原生胸链参数，不会调用手臂或腹部求解器。

## 安装

[使用教程](docs/USER_GUIDE.zh-CN.md) 介绍首次安装、BPC 迁移、MMD 配套和故障排查。

从 [Soma Dynamics 发布页](https://github.com/DevoLutioner/SomaDynamics/releases) 下载匹配游戏的安装包。

| 游戏 | 安装包 | 游戏内需要的依赖 |
| --- | --- | --- |
| Koikatu / Koikatsu Party（KK） | `SomaDynamics_2.3.0.21.zip` | `KKAPI.dll`、`KK_BepisPlugins/ExtensibleSaveFormat.dll` |
| Koikatsu Sunshine（KKS） | `SomaDynamics_KKS_2.3.0.21.zip` | `KKSAPI.dll`、`KKS_BepisPlugins/KKS_ExtensibleSaveFormat.dll` |

两版都需要 BepInEx 5，沿用同一插件 GUID 与卡片扩展数据格式。DLL 必须匹配游戏；
把 KK 包或 DLL 改名为 KKS 不能转换版本。

1. 关闭 `CharaStudio.exe` 和对应的 `Koikatu.exe` / `KoikatsuSunshine.exe`。
2. 将压缩包中的 `BepInEx\plugins\ThighPhysicsController\` 合并到游戏同名目录。
3. 启动游戏或 Studio，加载角色后按 `Insert` 打开面板。

配置文件位于：

`BepInEx\config\codex.koikatumanager.thighphysicscontroller.cfg`

## 界面逻辑

### 全身控制

在「设置与文件」打开「全身联调」可查看五个部位的目标平均值。调整其中一项会将五个部位的该项目标设为同值。

- `摆动强度 Swing`
- `柔顺度 Softness`
- `动作响应 Motion response`

三项范围均为 `0–2`：`0–1` 是常用区，`1–2` 是受安全限幅保护的增强区。

三档分别为「低 · 轻舞」「中 · 律动」「高 · 强拍」。三档都以胸臀和大腿表现舞蹈重心，小腿只保留较小的摆动。穿上上衣时，高档胸部的动作响应从裸身的 1.62 调为 1.48。已有卡片与 XML 仍可直接加载。

「常用调节」提供三档预设、五个部位和三个滑块。「高级调节」提供逐骨、轴向和求解系数。「设置与文件」提供全身联调、默认值、Timeline 及 XML。

### 部位控制

- 大腿、手臂、腹部：独立启用，使用明确的 Spring / Chain 动作按钮。
- Timeline 兼容开关为三档：关闭 / 手动（全部角色）/ 自动（仅 Timeline 实际驱动的角色
  在播放期间临时切换 Spring）；可设自定义快捷键一键翻转。
- 胸部、臀部：`启用参数接管` 只决定是否由插件覆盖原生链参数；关闭后恢复游戏原值，
  不会关闭游戏本身的碰撞物理。
- 常用调节页提供三项目标参数和当前部位的校准或复位。
- 高级页显示求解器、逐骨和轴向参数。「设置与文件」中的「预设文件」提供 XML 导入和导出。

### 默认值与预设

- 「默认值 Defaults」新增「男性角色默认关闭」，默认勾选。男性套卡时，Soma 的大腿、手臂、
  腹部、胸部和臀部全部关闭，优先于卡片启用状态、会话记忆、`Force enable` 和全局部位开关。
  胸臀关闭时不创建 Soma 原生参数接管；游戏和其他插件的原生物理保持各自行为。
- 需要某个男性角色使用物理时，可在其部位面板手动开启；换装保留手动选择，重新载入角色卡
  恢复男性默认关闭。取消此全局开关后，后续加载按原有默认/卡片逻辑处理。
  开启此开关也会关闭当前已加载男性的 Soma 部位，女性角色不受影响。
- 「默认值 Defaults」区提供五个部位的默认启用开关；勾选「应用到所有角色」后对所有
  角色生效（例如腹部偏瘦可全局默认关闭腹部），否则只对新加载且无卡数据的角色生效。
- 配置文件区新增【保存当前设置 Save】一键直写预设与【应用所选 Apply】一键应用；
  【设为默认】后，所有无卡数据的角色加载时自动套用该预设——多角色共用一套参数只需
  调整一次，身高/胸部差异由骨骼锚定的 Chain 基准自动适配。

参数实时生效并随角色卡保存。高级 XML 配置保存完整的五部位组合。

MMD 播放时，「动作响应」控制动作带出的摆幅。胸臀维持当前阻尼，腹部过滤快变输入。胸部与腹部均可单独调节，无需连带改变四肢。

### 复位

- `重设本部位`：只重置当前部位。
- `恢复姿态 Restore pose`：清除当前物理形变，不改参数。
- Studio/Timeline 换角色、换服装、切换或重播动作时只撤销 Soma 自身形变，并在新姿态
  连续稳定两帧后将其采纳为 Chain 基准，不会强制恢复角色卡初始姿势。

## 高级参数范围

| 参数 | 范围 | 说明 |
| --- | ---: | --- |
| Weight | 0–2 | 求解器总体作用量 |
| Gravity | -0.4–0.4 | 自定义 Spring / Chain 重力 |
| Motion gain | 0–10 | 动作输入原始增益 |
| Damping / Elasticity / Stiffness | 0–1 | 阻尼、弹性和刚性 |
| Inert | 0–1.5 | 自定义求解器惯性；原生链保持 0–1 |
| 回弹速度（旧 XML 名 JitterFreq） | 0–5 | 回弹系数倍率，1 为参考值 |
| 输入跟随（Motion smooth） | 0.05–1 | 越大越快跟随动作输入 |
| Per-bone Amp | 0–4 | 单骨位移幅度 |
| Axis / Rotation | 0–2 | 单骨轴向与旋转倍率 |
| Native Gravity | -0.003–0.003 | 胸臀原生链重力 |

所有卡片、XML 和 UI 输入都会执行有限值检查与范围钳制。

## 胸部状态

胸部按游戏实际状态保存：裸身、胸罩、上衣，以及 7 个坐标槽。高级页的
`复制到全部胸部状态` 可将当前胸部参数复制到全部状态。臀部使用一套共享参数。

推荐基线来源于原 BPC Auto Default 的 Bust / Hip Soft 参数，但界面和存档不再暴露
BPC 开发术语。完成迁移后，不需要同时启用以下旧插件：

- BreastPhysicsController
- BPC Auto Default
- DisableHipDynamicBones

## MMD 与防抖

- Chain 将骨骼旋转换算为世界空间切向位移，使 MMD 动作和 Studio 方向轴拖动采用一致的
  距离语义。
- 高帧率输入使用三采样中值保护去除孤立尖峰，不对正常舞蹈频段持续低通。
- 保留最短角度、速度、位移、旋转、leash 和非有限状态保护。
- 腹部只控制 `cf_s_waist01`；结构骨 `cf_s_waist02` 不参与形体物理。

## 兼容与数据版本

- 插件版本：`2.3.0.21`
- 卡片数据版本：`61`
- XML 版本：`5`
- GUID：`codex.koikatumanager.thighphysicscontroller`

v60 的实验胸臀 Spring 键会被安全忽略。兼容旧卡和 XML v1–v4。新版 XML 同时保存胸臀逐骨覆盖、胸部服装槽和 Chain 逐骨旋转倍率。
v54 是已归档的坏版本，不应回滚使用。

## 构建

需要 .NET 8 SDK 及对应游戏的程序集，在仓库根目录执行：

```powershell
# KK（默认）：net20，默认游戏目录 Z:\Koikatu
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Build-ThighPhysicsController.ps1 -Game KK

# KKS：net471，默认游戏目录 H:\KKS\KKS
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Build-ThighPhysicsController.ps1 -Game KKS
```

两版可分别通过 `-GameRoot` 或 `KOIKATU_BUILD_GAME_ROOT` / `KKS_BUILD_GAME_ROOT`
指定游戏目录。源代码共用，构建输出与中间文件按 `KK` / `KKS` 隔离。

正式构建会运行参数模型与运行时集成测试、胸臀实时应用安全契约、界面与版本检查。
生成 DLL 后还会检查游戏 API、存档库、Unity 类型引用和已移除的接触代码，防止打包错误版本。
即使传入 `-SkipTests`，程序集兼容性检查仍会执行。

KK 产物：

- `packaging\SomaDynamics_2.3.0.21\`
- `packaging\SomaDynamics_2.3.0.21.zip`
- `packaging\SomaDynamics_2.3.0.21.zip.sha256`

KKS 产物使用 `SomaDynamics_KKS_2.3.0.21` 前缀，具有相同的目录、ZIP 和 SHA-256 文件结构。

Issue #15 的失败对照、实际 KKS Unity 加载结果及验证范围见
[`docs/ISSUE-15-VALIDATION.md`](docs/ISSUE-15-VALIDATION.md)。

Issue #12/#13 的自动化复现、修复范围与待完成的实机验收见
[`docs/ISSUE-12-13-VALIDATION.md`](docs/ISSUE-12-13-VALIDATION.md)。
