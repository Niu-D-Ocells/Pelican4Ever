# 进入 preview 服务器（官方测试服务器）

**preview 服务器**是 Pelican 4Ever 的官方存档，在测试阶段向测试者和协作者
开放。它是一个**真实且持久**的服务器：时钟与真实时间 1:1 对应，
每天在 02:00 自动换日，而且你下线后存档也不会重启。

> **preview 服务器要求完整的模组包，且必须是精确版本。** 它并不是一个
> "开放"的服务器：如果你缺少某个模组或版本不一致，服务器会在你进入时把你踢出。

相关文档：[despliegue/cliente.zh-CN.md](despliegue/cliente.zh-CN.md)（完整的客户端指南）·
[despliegue/cliente-android.zh-CN.md](despliegue/cliente-android.zh-CN.md)（Android 指南，仅限客户端模式）

---

## 1. 要求

| 项目 | 版本 |
| --- | --- |
| Stardew Valley | 1.6.15（PC）· **1.6.15.3**（Android，仅限客户端） |
| SMAPI | PC：4.1 或更高 · Android（NRTnarathip，仅限客户端）：**SMAPI v4.3.2.1**（搭配 **SMAPI Launcher v1.1.7**） |
| Pelican 4Ever | PC 端 **0.7.0+** · Android 端 **0.7.1+**（当前版本 `0.7.1`，最低兼容版本见 [ADR-0012](adr/0012-client-version-compatibility-and-branching.md)） |
| 模组包 | **精确版本**（见下表；Android 端请查看 [despliegue/cliente-android.zh-CN.md](despliegue/cliente-android.zh-CN.md) 中的 `SpaceCore` 说明） |
| 设备批准 | 是，需要配对 |

### 服务器要求的模组包

| 模组 | UniqueID | 版本 |
| --- | --- | --- |
| Content Patcher | `Pathoschild.ContentPatcher` | 2.9.1 |
| SpaceCore | `spacechase0.SpaceCore` | 1.28.4 |
| Fashion Sense | `PeacefulEnd.FashionSense` | 7.5.0 |
| Dr4co Dragon Body | `Dr4co.Stardew.FashionSenseBody` | 0.5.0 |
| Nature In The Valley | `Nature.NatureInTheValley` | 1.3.4 |
| Nature In The Valley Content | `Nature.NatureInValleyContent` | 1.3.4 |
| SH's Wild Animals In The Valley | `SmolHooman.WildAnimalsInTheValley` | 1.2.1 |
| Pelican 4Ever NITV Compat | `Pelican4Ever.NITVCompat` | 1.0.0 |

服务器**没有**安装的模组不会被要求。你多装的模组也不会被
检查。完整列表见本指南中的表格。

---

## 2. 分步操作

### 第 1 步 · 加入 Discord

加入官方 Discord 服务器：<https://discord.gg/kKxqKGK7b9>

测试时段、模组包的版本变更都会在那里公布，错误报告也在那里收集。

### 第 2 步 · 安装模组和模组包

把 [`Pelican4Ever.0.7.1.zip`](https://github.com/Niu-D-Ocells/Pelican4Ever/releases/tag/0.7.1) 解压到你的 `Mods/` 文件夹内部，并按上面表格中的
**精确版本**安装模组包的其余部分。路径与权限的细节见
[despliegue/cliente.zh-CN.md](despliegue/cliente.zh-CN.md)。

### 第 3 步 · 通过直连 IP 连接

在游戏中：**合作 → 加入局域网游戏**（*直接连接*），填入 Discord 中给出的
**preview 服务器的 IP 和端口**。

### 第 4 步 · 首次尝试：指纹

服务器受设备白名单保护。首次尝试时：

1. 模组会生成（或已经有了）你的密钥，位于 `Mods/Pelican4Ever/data/device_key.json`。
2. 加密握手（`P4E\x02`）验证你的密钥是真实的。
3. 由于你的设备未获授权，服务器会**登记该请求并断开你的连接**，
   同时显示你的**短公钥指纹**：12 位十六进制，例如 `a1b2c3d4e5f6`。

### 第 5 步 · 在 `#pelican-gate` 验证你的设备

把你的 12 位十六进制**短指纹**粘贴到 Discord 的 **`#pelican-gate`** 频道（无需先输入任何命令；
你的 Discord `@用户名` 会自动关联为别名）：

- 如果**自动批准**已开启，且初始观察期有空闲名额（`15 分钟`，同时最多 `2` 人），Yuki 会立即
  批准你，并向你开放农场主频道（`15 分钟 → 2 小时观察 [释放名额] → 24 小时 + 1 次换日`）。
- 如果自动批准已关闭，Yuki 会通知服主来批准你的指纹。

批准绑定到你的设备密钥，而不是你的 IP：即使路由器的 IP 发生变化，你仍然可以进入。

### 第 6 步 · 进入

用相同的 IP 和端口再次选择*直接连接*。这次服务器会识别你的指纹，并
打开**农场工选择界面**：

- **新测试者：** 任选一个空闲槽位。它会永久且专有地绑定到
  你的设备。
- **其他玩家的槽位：** 会灰显并带有 `[De otro jugador]` 标签，点击
  被禁用。

如果你有一个之前使用过的角色（例如你来自封闭测试阶段），
向房主索要，让他把它绑定到你的新指纹。

---

## 3. 需要测试的内容

这是一个测试阶段：你反馈的内容都会进入待办列表。值得观察的有：

| 系统 | 需要观察 |
| --- | --- |
| **1:1 时钟** | 游戏内时间与真实时间一致（1 个真实日 = 1 个游戏日） |
| **深夜冻结（NightHold）** | 在 **01:50** 到 **06:00** 之间时钟冻结在 `2550`：可以在夜里游玩而不会晕倒 |
| **换日** | 在 **02:00** 日期推进；HUD 上提前 10 分钟提醒，并有音效提示 |
| **居所** | 中央广场以及向东的桥梁通往 16 处居所；每位邻居都有农场（8 种类型）和私人洞穴；`/residencia` 可更改权限（`关闭`、`仅好友`、`公开`） |
| **异步休息** | 你可以上床睡觉并退到菜单，不会暂停世界，也不会把任何人赶出去 |
| **饱腹值与「吃饱」增益** | 吃任何食物都会提升该栏；饱腹值 ≥ 1/4 时，「吃饱」增益允许坐着恢复精力 |
| **温泉** | 造访温泉水道可在 2 个真实小时内最多恢复 120 点精力和生命值 |
| **邻里集市** | 买卖农作物和手工产品，即使买家已离线也能完成结算 |
| **聊天** | `/g` 全局，`/l` 邻近，`/w` 私语 |
| **NITV 野生动物** | 16 处居所、广场和桥梁上的动物与昆虫（需要兼容扩展包） |
| **宠物** | 从客户端的**动物**标签页收集和领养宠物 |

---

## 4. preview 上的常见问题

### 我一进去就被踢出

这是**模组包**的问题：服务器要求每个模组都使用精确版本，并在初始握手时把你踢出。
服务器日志会给出确切原因（`player.rejected`）：

- `没有服务器要求的模组包：缺少 <ID> <版本>。` → 缺少该模组。
- `没有服务器要求的模组包：<ID> <你的版本>（服务器使用 <版本>）。` → 版本
  不一致。
- `未使用 SMAPI。` → 你没用 SMAPI 启动游戏。
- `版本不兼容（……）` → 你的模组版本不一致（按 *major.minor* 比较）。

### 「`<指纹>`: Pairing Code, write this in the #pelican-gate channel…」

你的设备还不在白名单中。复制消息开头的 12 位指纹，并在接下来的 15 分钟内粘贴到 Discord 的
`#pelican-gate` 频道。如果初始名额已满（15 分钟观察期 `2/2`），一旦有玩家进入 2 小时观察阶段，
就会空出名额。

### 他们换了我的 IP，现在进不去

指纹不依赖 IP：一旦获批，你就一直能进入。如果被踢出，问题在于模组版本，
或者服务器重启时重新加载了白名单：到 Discord 上询问。

### 我换了电脑

把 `Mods/Pelican4Ever/data/device_key.json` 复制到新设备，你就会凭同一份
批准进入。如果文件不在了，请让对方把你的新指纹绑定到你的角色。

### 游戏很卡或我掉线了

- 服务器是持久运行的，负载由它承担；如果你的设备很卡，请检查你的图形设置。
- 偶尔掉线在家庭网络中很正常：世界继续运行，你凭同一指纹再次
  进入即可。

---

## 5. 在哪里反馈问题

- **Discord：** 频道 `#bugs-feedback`，或私信开发团队。
- 请包含：你当时在做什么、你期望发生什么、实际发生了什么，以及你设备的
  **短指纹**（12 位十六进制的那个），如果是连接问题的话。
