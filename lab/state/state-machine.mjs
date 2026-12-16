// 离线证据状态机（纯 JS，无依赖；仅合成样本，不接触游戏）。
// 职责：把逐帧的、带噪声的观察压成一份可信任的当前局面。
// 硬边界：
//   - 已选只来自明确的正向证据（chosen-confirm + confirmed:true）。
//   - 不从“候选消失”“点击位置”“属性变化”猜测已选。
//   - 重连 / 信息不完整 → 暂停并清空证据，不沿用旧结论。
//   - 退局清空；换局（playerId/gameId 变化或 epoch 变化）不串局。

export const STATUS = {
  NEEDS_SESSION: 'needs_session', // 还没有绑定玩家 / 对局
  COLLECTING: 'collecting',       // 已绑定，但证据还不足以给出结论
  READY: 'ready',                 // 本轮全部候选槽去抖达标且已选数量符合本轮期望
  PAUSED: 'paused',               // 重连或信息不完整：隐藏结果，不沿用旧结论
  ENDED: 'ended',                 // 已退局，状态已清空
};

export const RESET_REASONS = {
  LEFT_GAME: 'left_game',
  GAME_SWITCHED: 'game_switched',
};

export const DEFAULT_CONFIG = {
  stableFrames: 3, // 同一 slot 连续 N 帧同一张卡才采信
  expectedSlots: 3, // 本轮候选槽应有数量；全部去抖达标才算本轮完整
  expectedChosenCount: 0, // 本轮开始前应有几个已选（第一轮 0）
};

const isStr = (v) => typeof v === 'string' && v.trim().length > 0;
const clone = (s) => JSON.parse(JSON.stringify(s));

function blank() {
  return {
    status: STATUS.NEEDS_SESSION,
    session: null,
    slots: {},               // slotId -> { cardId, seenFrames, source }
    stable: {},              // 去抖达标的候选 slotId -> cardId
    chosen: [],              // 已选强化（正向证据）
    equipment: [],           // 已购装备（整帧完整时更新）
    refresh: { total: null, used: null, remaining: null },
    pausedReason: null,
    endedReason: null,
    frameId: 0,
    epoch: 0,
    round: 1,
    stableCount: 0,
    lastFrameId: -1,
  };
}

function verifyEvidence(ev) {
  if (!ev || typeof ev !== 'object') return null;
  if (ev.kind !== 'chosen-confirm') return null;
  if (ev.confirmed !== true) return null;
  if (!isStr(ev.id) && !isStr(ev.name)) return null;
  const key = isStr(ev.id) ? ev.id : ev.name;
  return {
    key,
    name: isStr(ev.name) ? ev.name : key,
    slotId: isStr(ev.slotId) ? ev.slotId : null,
    evidence: 'chosen-confirm',
  };
}

export function createStateMachine(config = {}) {
  const cfg = { ...DEFAULT_CONFIG, ...config };
  let state = blank();

  // 开局默认的轮次期望：第一轮 0 个已选、3 个槽（可被 config / setExpectedSlots 覆盖）。
  const baseExpectedChosenCount = Number.isInteger(cfg.expectedChosenCount) ? cfg.expectedChosenCount : 0;
  const baseExpectedSlots = Number.isInteger(cfg.expectedSlots) ? cfg.expectedSlots : DEFAULT_CONFIG.expectedSlots;

  function resetTo(session, epoch) {
    state = blank();
    state.epoch = epoch;
    state.session = session ? { ...session } : null;
    state.status = session ? STATUS.COLLECTING : STATUS.NEEDS_SESSION;
    // 换局 / 退局 / 新会话：轮次期望回到默认（不能把上一局的 expectedChosenCount 带过来）。
    cfg.expectedChosenCount = baseExpectedChosenCount;
    cfg.expectedSlots = baseExpectedSlots;
  }

  function pause(reason) {
    state.status = STATUS.PAUSED;
    state.pausedReason = reason;
    state.slots = {};
    state.stable = {};
    state.stableCount = 0;
    state.chosen = [];
    state.equipment = [];
    state.refresh = { total: null, used: null, remaining: null };
  }

  function incompleteReason(f) {
    if (f.connection !== 'ok') return 'connection_not_ok';
    if (!Array.isArray(f.candidates)) return 'candidates_missing';
    if (!Array.isArray(f.equipment)) return 'equipment_missing';
    if (!f.refresh || typeof f.refresh !== 'object') return 'refresh_missing';
    if (!Number.isInteger(f.refresh.remaining) || f.refresh.remaining < 0) return 'refresh_remaining_missing';
    return null;
  }

  function normalize(frame) {
    if (!frame || typeof frame !== 'object') return null;
    return {
      frameId: Number.isInteger(frame.frameId) ? frame.frameId : state.frameId + 1,
      session: frame.session ?? null,
      candidates: frame.candidates,
      chosenEvidence: Array.isArray(frame.chosenEvidence) ? frame.chosenEvidence : [],
      equipment: frame.equipment,
      refresh: frame.refresh ?? null,
      connection: frame.connection ?? 'ok',
      leftGame: frame.leftGame === true,
    };
  }

  function apply(frame) {
    const f = normalize(frame);
    if (!f) return clone(state);

    // 已退局：必须重新 bindSession 才接受新帧，避免上一局残留。
    if (state.status === STATUS.ENDED && !f.leftGame) return clone(state);

    // 退局最先处理：无论帧里还有什么，直接清空。
    if (f.leftGame) {
      const epoch = state.epoch + 1;
      resetTo(null, epoch);
      state.status = STATUS.ENDED;
      state.endedReason = RESET_REASONS.LEFT_GAME;
      return clone(state);
    }

    // 换局保护：帧里带了不同的 session → 清空重来，不串局。
    if (f.session && state.session) {
      const switched = f.session.playerId !== state.session.playerId || f.session.gameId !== state.session.gameId;
      if (switched) {
        resetTo({ ...f.session }, state.epoch + 1);
      }
    } else if (f.session && !state.session) {
      state.session = { ...f.session };
      state.status = STATUS.COLLECTING;
    }

    // 连接 / 信息不完整：暂停并清空证据。
    const bad = incompleteReason(f);
    if (bad) {
      pause(bad);
      return clone(state);
    }
    if (state.status === STATUS.PAUSED) {
      state.status = STATUS.COLLECTING;
      state.pausedReason = null;
    }

    // 重复或倒退的旧帧：不计入新的证据，避免“旧帧补足去抖”。
    if (f.frameId <= state.lastFrameId) return clone(state);

    state.lastFrameId = f.frameId;
    state.frameId = f.frameId;

    // 候选连续帧去抖：同 slot 同一卡连续 stableFrames 帧 → 采信。
    const nextSlots = {};
    const nextStable = {};
    for (const c of f.candidates) {
      if (!c || !isStr(c.slotId) || !isStr(c.cardId)) continue;
      const prev = state.slots[c.slotId];
      const seen = prev && prev.cardId === c.cardId ? prev.seenFrames + 1 : 1;
      nextSlots[c.slotId] = { cardId: c.cardId, seenFrames: seen, source: c.source ?? 'candidate' };
      if (seen >= cfg.stableFrames) nextStable[c.slotId] = c.cardId;
    }
    state.slots = nextSlots;
    state.stable = nextStable;
    state.stableCount = Object.keys(nextStable).length;

    // 已选：只收明确正向证据。
    for (const ev of f.chosenEvidence) {
      const a = verifyEvidence(ev);
      if (!a) continue;
      if (!state.chosen.some((x) => x.key === a.key)) state.chosen.push(a);
    }

    state.equipment = f.equipment.map((e) => ({ ...e }));
    state.refresh = {
      total: Number.isInteger(f.refresh.total) ? f.refresh.total : null,
      used: Number.isInteger(f.refresh.used) ? f.refresh.used : null,
      remaining: f.refresh.remaining,
    };

    state.status = isReady() ? STATUS.READY : STATUS.COLLECTING;
    return clone(state);
  }

  // 本轮是否达到 READY：
  //   - 当前轮的全部 expectedSlots 个槽都去抖达标；
  //   - 已选数量恰好等于 expectedChosenCount（第一轮 0 个，之后 +1）；
  //   - 不是暂停 / 退局 / 无会话；
  //   - 这一帧不是重复旧帧（frameId 必须递增）。
  function isReady() {
    if (!state.session) return false;
    if (state.status === STATUS.PAUSED || state.status === STATUS.ENDED) return false;
    if (state.stableCount !== cfg.expectedSlots) return false;
    if (state.chosen.length !== cfg.expectedChosenCount) return false;
    return true;
  }

  return {
    get state() { return clone(state); },
    set config(patch) { Object.assign(cfg, patch); },

    bindSession(session) {
      if (!session || !isStr(session.playerId) || !isStr(session.gameId)) {
        throw new Error('session 需要 playerId 与 gameId');
      }
      const same = state.session && state.session.playerId === session.playerId && state.session.gameId === session.gameId;
      if (!same) resetTo({ ...session }, state.epoch + 1);
      return clone(state);
    },

    setConnection(status) {
      if (status !== 'ok') pause(status);
      else if (state.status === STATUS.PAUSED) state.status = state.session ? STATUS.COLLECTING : STATUS.NEEDS_SESSION;
      return clone(state);
    },

    leaveGame() {
      resetTo(null, state.epoch + 1);
      state.status = STATUS.ENDED;
      state.endedReason = RESET_REASONS.LEFT_GAME;
      return clone(state);
    },

    // 进入下一轮：上一轮候选槽全部作废（必须重新去抖），
    // 已选正向证据保留；expectedChosenCount 变为当前已选数量（下一轮应继承它们）。
    advanceRound(nextRound = state.round + 1) {
      if (!state.session || state.status !== STATUS.COLLECTING || nextRound !== state.round + 1
          || state.chosen.length !== cfg.expectedChosenCount + 1) return clone(state);
      state.round = nextRound;
      state.slots = {};
      state.stable = {};
      state.stableCount = 0;
      state.status = state.session ? STATUS.COLLECTING : STATUS.NEEDS_SESSION;
      cfg.expectedChosenCount = state.chosen.length;
      return clone(state);
    },

    // 显式设置本轮应有槽数（例如某些轮次只有 2 个候选槽）。
    setExpectedSlots(n) {
      cfg.expectedSlots = n;
      return clone(state);
    },

    ingest: apply,
  };
}

export default createStateMachine;