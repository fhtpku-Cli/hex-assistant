// 确定性合成样本（仅演示用，非真实掉率；不复刻游戏客户端）。
// 芮尔首轮候选（lead 提供）：吞噬灵魂、火上浇油、循环往复；
// 补充素材：虚幻武器、屹立不倒、罪恶快感！、无限循环往复。
// 注意：本文件的 refresh 数字、权重均为演示虚构，不代表真实规则。

export const SESSION_A = { playerId: 'demo-player-1', gameId: 'demo-game-1' };
export const SESSION_B = { playerId: 'demo-player-1', gameId: 'demo-game-2' };

// 两维收益（upside 上限 / safety 稳健）为演示虚构数值，非真实平衡数据。
export const C = {
  swallow: { slotId: 'slot-1', cardId: 'card-swallow', label: '吞噬灵魂', upside: 3, safety: 2 },
  fuel:    { slotId: 'slot-2', cardId: 'card-fuel', label: '火上浇油', upside: 2, safety: 2 },
  loop:    { slotId: 'slot-3', cardId: 'card-loop', label: '循环往复', upside: 2, safety: 3 },
  phantom: { slotId: 'slot-4', cardId: 'card-phantom', label: '虚幻武器', upside: 3, safety: 2 },
  stand:   { slotId: 'slot-5', cardId: 'card-stand', label: '屹立不倒', upside: 1, safety: 4 },
  guilt:   { slotId: 'slot-6', cardId: 'card-guilt', label: '罪恶快感！', upside: 2, safety: 1 },
  infLoop: { slotId: 'slot-7', cardId: 'card-inf-loop', label: '无限循环往复', upside: 3, safety: 2 },
};

/** 一轮完整“首轮候选”帧：三张卡，无已选证据，剩余刷新 2 次。 */
export function roundOneFrame(frameId = 1) {
  return {
    frameId,
    session: SESSION_A,
    candidates: [C.swallow, C.fuel, C.loop],
    chosenEvidence: [],
    equipment: [],
    refresh: { total: 2, used: 0, remaining: 2 },
    connection: 'ok',
  };
}

/** 连续 N 帧同样的首轮候选，用于候选去抖。 */
export function steadyFrames(n = 3, startId = 1) {
  const out = [];
  for (let i = 0; i < n; i++) out.push(roundOneFrame(startId + i));
  return out;
}

/** 正向已选证据：玩家确认选了“吞噬灵魂”。 */
export function chosenSwallow(frameId = 5) {
  return {
    frameId,
    session: SESSION_A,
    candidates: [C.fuel, C.loop],
    chosenEvidence: [{ kind: 'chosen-confirm', confirmed: true, id: 'card-swallow', name: '吞噬灵魂', slotId: 'slot-1' }],
    equipment: [{ id: 'eq-1', name: '多兰之刃' }],
    refresh: { total: 2, used: 1, remaining: 1 },
    connection: 'ok',
  };
}

/** 第二轮：继承已选“吞噬灵魂”，候选换成新的一批（3 个槽）。 */
export function roundTwoFrame(frameId = 20, chosen = null) {
  // chosen: 已确认的 cardId（来自上一轮），null 表示本轮不带已选证据。
  const chosenById = { 'card-swallow': '吞噬灵魂', 'card-phantom': '虚幻武器' };
  return {
    frameId,
    session: SESSION_A,
    candidates: [C.phantom, C.stand, C.guilt],
    chosenEvidence: chosen
      ? [{ kind: 'chosen-confirm', confirmed: true, id: chosen, name: chosenById[chosen] ?? chosen, slotId: null }]
      : [],
    equipment: [{ id: 'eq-1', name: '多兰之刃' }],
    refresh: { total: 2, used: 1, remaining: 1 },
    connection: 'ok',
  };
}

/** 第二轮连续 N 帧（同一批候选）→ 用于去抖。 */
export function roundTwoFrames(n = 3, startId = 20, chosen = 'card-swallow') {
  const out = [];
  for (let i = 0; i < n; i++) out.push(roundTwoFrame(startId + i, chosen));
  return out;
}

/** 仅“候选消失”的帧：没有任何明确已选证据（应被拒绝）。 */
export function disappearOnlyFrame(frameId = 5) {
  return {
    frameId,
    session: SESSION_A,
    candidates: [C.fuel, C.loop],
    chosenEvidence: [],
    equipment: [],
    refresh: { total: 2, used: 1, remaining: 1 },
    connection: 'ok',
  };
}

/** 重连信息不完整：connection 不是 ok，候选/刷新缺失。 */
export function reconnectingFrame(frameId = 6) {
  return {
    frameId,
    session: SESSION_A,
    candidates: null,
    chosenEvidence: [],
    equipment: null,
    refresh: null,
    connection: 'reconnecting',
  };
}

/** 换局：同一玩家、另一个 gameId。 */
export function nextGameFrame(frameId = 10) {
  return {
    frameId,
    session: SESSION_B,
    candidates: [C.phantom, C.stand, C.guilt],
    chosenEvidence: [],
    equipment: [],
    refresh: { total: 3, used: 0, remaining: 3 },
    connection: 'ok',
  };
}

/** 退局帧。 */
export function leftGameFrame(frameId = 20) {
  return { frameId, session: SESSION_A, leftGame: true };
}