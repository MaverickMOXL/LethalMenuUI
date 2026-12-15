# LethalMenuUI 实验玩法学（killbind / selfkick）

> 这份文档对应源码 `Gamble.cs`，配置段 `[Gamble]`。
> 两个功能都是从群员脑洞里捞出来、按「极低概率随机事故」的思路实现的，属于**实验性测试玩法**，默认总开关关闭。

---

## 1. 一句话说明

| 功能 | 作用 | 默认概率 | 判定节奏 |
| --- | --- | --- | --- |
| killbind | 把自己处决，在游戏里死亡 | 每局 1/1000 | 每局（每次落地）只掷一次骰 |
| selfkick | 强制退出房间，回到主菜单 | 每次检查 1/10000 | 玩满 1 天后开始，每 1 秒掷一次 |

两个功能互不影响，各自有独立开关，也可以只启用其中一个。

---

## 2. killbind：每局一次的自尽抽奖

### 触发链路（从零讲）

1. 飞船落到星球那一刻（`StartOfRound.shipHasLanded` 由 false 变 true），模组记一次「新的一局开始」。
2. 立刻掷一次骰：`Random.Range(0, 1000) == 0`，命中率正好 1/1000。
3. 命中后不是立刻死，而是先抽一个随机等待时间（默认 10~120 秒），并在 HUD 上弹一条警告：
   > killbind：本轮你被抽中了，约 XX 秒后自动处决。
4. 等待时间到了，检查玩家还活着，调用原版死亡流程 `PlayerControllerB.KillPlayer(...)`。

### 为什么用「一次掷骰 + 随机延迟」

- 如果每帧都掷，概率会随帧率膨胀，落地几秒就可能必死，完全不是「千分之一」；
- 每局只掷一次，才符合「每局游戏一千分之一」的直觉；
- 加随机延迟，是为了让人不是一落地就倒，而是玩到一半突然出事，更符合「事故」的观感。

### 死亡是不是别人也能看见

是。`KillPlayer` 内部会调用 `KillPlayerServerRpc`，把死亡状态、尸体、掉落物同步给整个房间，效果和你被弹簧头撞死一模一样。模组没有自己造同步，走的是原版接口。

---

## 3. selfkick：玩一天之后的断线抽奖

### 触发链路（从零讲）

1. 每完成一天（玩家从星球起飞离开，`shipHasLanded` 由 true 变 false），模组把「已完成天数」+1。
2. 等已完成天数 ≥ `SelfKickAfterDays`（默认 1，也就是玩完一整天之后），才开始进入判定阶段，并在日志里打一行 `selfkick 已进入判定阶段`。
3. 之后每 `SelfKickCheckIntervalSec`（默认 1 秒）掷一次骰：`Random.Range(0, 10000) == 0`。
4. 命中就先弹提示「连接突然中断了，你正在退出房间…」，1.5 秒后调用 `GameNetworkManager.Disconnect()`。

### 为什么是「按间隔掷」而不是「每局掷一次」

`GameNetworkManager.Disconnect()` 内部会断网、存档、加载主菜单，和菜单里点「离开」完全等价。如果一天只掷一次 1/10000，那基本永远看不到；改成每秒检查，概率分母还是你要求的「万分之一」，但累计起来才有实感：

| 检查间隔 | 单次概率 | 平均多久撞上一次 |
| --- | --- | --- |
| 1 秒 | 1/10000 | 约 2.8 小时游玩时长 |
| 5 秒 | 1/10000 | 约 13.9 小时 |
| 60 秒 | 1/10000 | 约 166 小时 |

想更容易看到，把分母调小（比如 100）比调间隔更直观。

---

## 4. 配置项（`BepInEx/config/LethalMenuUI.cfg`，段 `[Gamble]`）

| 键 | 类型 | 默认 | 说明 |
| --- | --- | --- | --- |
| `Enabled` | bool | false | 总开关，两个功能共用 |
| `KillBindEnabled` | bool | true | killbind 单独开关 |
| `KillBindOneInN` | int | 1000 | 概率分母，1 = 每局必死（验证流程用） |
| `KillBindDelayMinSec` | float | 10 | 命中后最短等待秒数 |
| `KillBindDelayMaxSec` | float | 120 | 命中后最长等待秒数，小于最小值时按最小值算 |
| `SelfKickEnabled` | bool | true | selfkick 单独开关 |
| `SelfKickOneInN` | int | 10000 | 概率分母，1 = 下次检查必踢 |
| `SelfKickAfterDays` | int | 1 | 玩满几天后开始判定，0 = 落地就开始 |
| `SelfKickCheckIntervalSec` | float | 1 | 检查间隔（秒），范围 0.2~60 |

改完保存即生效，不需要重启游戏（BepInEx 配置是运行时读 `ConfigEntry.Value`）。

---

## 5. 怎么验证（不用真的等一千局）

把分母改成 1，其它保持默认：

```ini
[Gamble]
Enabled = true
KillBindOneInN = 1
SelfKickOneInN = 1
```

- 落地瞬间日志会出现 `killbind 掷骰（第 1 局）：1/1 → 命中`，10~120 秒后玩家倒地；
- 玩完一天回飞船、第二天再落地，`selfkick 已进入判定阶段` 出现后 1 秒内被断线回主菜单。

验证完记得把分母改回去（1000 / 10000），否则每局必死、每分钟必踢。

日志位置：`BepInEx/LogOutput.log`，搜 `[LethalMenuUI] killbind` 或 `[LethalMenuUI] selfkick`。

---

## 6. 边界与注意事项

- **纯本地判定**：掷骰只发生在你自己这台机器上，不经过服务器。所以不会出现「别人替你掷骰」的情况，也不会影响其他人的概率。
- **自己是房主时 selfkick 会关房间**：`Disconnect()` 对 host 等于关闭房间，其他人会一起掉线。这一点和原版「房主退出」一致，不是模组加的行为。
- **不在飞船里判定**：selfkick 只在星球上（`shipHasLanded` 为 true）累计检查，在飞船里等待、在过场动画里都不算。
- **玩家已死时不再 selfkick**：死了就不再触发断线，避免一局里连带退房，把死亡这一局直接报废。
- **不修改原版任何数值**：不改血量、不改伤害、不改概率表，只是在原版接口上「按概率替你按一次按钮」。
- **默认 10~120 秒延迟是可调的**：如果你想要「一落地就死」，把 `KillBindDelayMinSec` 和 `KillBindDelayMaxSec` 都设 0。

---

## 7. 源码速查

| 位置 | 内容 |
| --- | --- |
| `Gamble.cs` | 全部逻辑：配置绑定、局/天数追踪、两个玩法的掷骰与执行 |
| `Gamble.Install` | 由 `LethalMenuUIPlugin.Awake` 调用，挂常驻驱动 `GambleDriver` |
| `Gamble.TrackLanding` | 用 `shipHasLanded` 的上升/下降沿判「开局 / 一天结束」 |
| `Gamble.ArmKillBind` / `TickKillBind` | killbind 掷骰与执行 |
| `Gamble.TickSelfKick` / `ArmSelfKick` / `DoDisconnect` | selfkick 检查、提示与断线 |

