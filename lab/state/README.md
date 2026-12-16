# 离线证据状态机与刷新分析实验

本目录是纯离线、无依赖的 JavaScript 实验：把逐帧观察压成一份可信任的当前局面，再判断“这一轮该选谁、要不要刷新”。不接前端，不访问游戏，不读游戏数据，所有数字与卡名都是演示样本。

## 文件

- `state-machine.mjs`：证据状态机。`createStateMachine(config)` 返回 `{ state, config, bindSession, setConnection, leaveGame, advanceRound, setExpectedSlots, ingest }`。
- `refresh-analysis.mjs`：刷新分析实验。`analyzeBoard(board, options)` 返回 `{ ok, confidence, recommendation, refresh, probability, warnings, experiment }`。
- `fixtures.mjs`：确定性合成样本（芮尔首轮三张卡 + 补充素材），不代表真实掉率或同品质规则。
- `state-machine.test.mjs` / `refresh-analysis.test.mjs` / `scenario.test.mjs`：node:test 测试与端到端时序。

## 硬约束

- 已选只来自明确的正向证据（`chosen-confirm` 且 `confirmed: true`）。“候选消失”“点击位置”“属性变化”一律不算已选。
- 候选要同一 slot 连续 `stableFrames` 帧同一张卡才采信（默认 3 帧）。
- 重连 / 信息不完整（connection 不是 ok、缺 candidates / equipment / refresh.remaining）→ 暂停并清空，不沿用旧结论。
- 退局清空；换局（playerId / gameId 变）清空，不串局。
- 重复或倒退的旧帧（frameId 不递增）不计入新的证据。
- 未知卡池不出概率：`probability` 永远为 null，只给提醒；只有显式给到完整、可信的合成权重与可选池时才做期望净提升分析。

## READY 条件（按轮次）

`config.expectedSlots`（默认 3）指定本轮应有几个候选槽；`config.expectedChosenCount`（默认 0）指定本轮开始时应有几个已选。
同时满足才 READY：

1. 本轮全部 `expectedSlots` 个槽都去抖达标；
2. `chosen` 数量恰好等于 `expectedChosenCount`（第一轮 0 个，无需等已选；之后每轮 +1）；
3. 不是暂停 / 退局 / 无会话；
4. 这一帧不是重复旧帧。

`advanceRound()` 仅在已绑定会话且处于收集状态、已确认数量恰好比本轮期望多一张时允许前进一轮。上一轮候选槽作废，已选证据跨轮继承。跳轮、重复调用、暂停或退局时保持原状。

## 逐槽刷新实验

仅分析 `status === 'ready'` 且候选有完整二维评分的局面。`pool.weightsKnown` 必须为 `true`，优先使用显式的 `pool.optionalPool`，否则使用 `pool.cards`。排除已选和当前所有候选后，每张可抽卡都要有 `cardId`、正权重 `weight` 和同尺度综合分 `expected`。`refresh.opportunityCost` 必须显式给出非负数，或按剩余次数提供，如 `{ 2: 0.25, 1: 1 }`。这些数值仅供合成测试。

对每个槽单独模拟一次替换。逐个比较抽到的卡与其余槽中的最高综合分，取较大值后按权重求平均，再减去刷新前最高综合分和机会成本。兼容字段 `probability` 存放逐槽结果 `bySlot` 和净收益最高的槽，净收益可为负。证据不足、过滤后无卡或次数用尽时该字段为 `null`。这里没有验证真实品质约束、抽取概率或多次刷新策略。

## 双推（split）判定

每张候选有两个独立维度：`upside`（上限）与 `safety`（稳健），各有最低门槛 `floor`（默认 1）。双推需要同时满足：两张都过门槛；两维各自领先的是不同的卡；两个方向差距都严格大于 `splitGap`（默认 1）。同向同分、两张都差、差距不够明显 → 都只单推。

可选 `options.thresholds` 覆盖 `floor` / `splitGap`；可选 `options.scoreOf(candidate, board)` 反事实钩子（返回数字或 `{ upside, safety }`），用来演示换装备 / 换已选会改变建议。`experiment: true` 声明这是实验模型，不是已验证的推荐。

## 运行

```powershell
node --test lab/state/*.test.mjs
```
