// 离线刷新分析实验（纯 JS，无依赖；仅合成样本，不接触游戏）。
// 声明：这是“实验”，不是已验证的推荐模型。没有真实证据时只做定性判断或拒绝给结论。
//
// 两维收益（每张候选的两个独立维度）：
//   upside：这一张本身的强度上限（越高越好）
//   safety：稳健性 / 下限（越高越好）
// 每维都有最低门槛（floor）；低于 floor 的候选只是“陪跑”，不能当作双推的一方。
// 双推（split）需要同时满足：
//   1) 两张都过最低门槛（都优质）；
//   2) 两张的“优胜维度”不同——一张更高上限、另一张更稳健；
//   3) 两者差距明显（超过 gap 阈值）。
// 同向同分、或两张都差 → 仍然单推。
//
// 概率：只有显式给到“完整可信的合成权重 + 可选池”时，才做期望净提升分析；
// 否则 probability 永远为 null，不编数字、不展示概率。已选/已在手的卡不算其掉率。

export const CONFIDENCE = { SINGLE: 'single', SPLIT: 'split' };

export const REFRESH_ACTION = {
  PICK_NOW: 'pick_now',                   // 没有剩余刷新机会
  INSUFFICIENT_INFO: 'insufficient_info', // 无证据，只能定性或拒绝结论
  EVALUATE: 'evaluate',                   // 有完整可信权重时，给出期望净提升分析
};

export const DEFAULT_THRESHOLDS = {
  floor: 1,        // 每维最低门槛
  splitGap: 1,     // 两个方向的差距达到多少才算“明显”
};

function num(v) { return typeof v === 'number' && Number.isFinite(v); }


/**
 * analyzeBoard(board, options)
 * board: {
 *   status: 'ready',
 *   candidates: [{ slotId, cardId, label, upside, safety }],
 *   chosen: [...], equipment: [...],
 *   refresh: { total, used, remaining, opportunityCost },
 *   pool?: { weightsKnown: true, cards: [{cardId, weight, expected}], optionalPool?: [{cardId, weight, expected}] }
 * }
 */
export function analyzeBoard(board, options = {}) {
  const warnings = [];
  if (!board || typeof board !== 'object') {
    return { ok: false, code: 'invalid_board', reason: '缺少可分析的局面', warnings };
  }
  if (board.status !== 'ready') {
    return { ok: false, code: 'not_ready', reason: '状态未就绪（证据不足或已暂停），不输出结论', warnings };
  }
  const candidates = board.candidates;
  if (!Array.isArray(candidates) || !candidates.length || candidates.some(c => !c?.slotId || !c.cardId)
      || new Set(candidates.map(c => c.slotId)).size !== candidates.length) {
    return { ok: false, code: 'no_candidates', reason: '候选缺失或槽位重复', warnings };
  }
  const remaining = Number.isInteger(board.refresh?.remaining) ? board.refresh.remaining : null;
  if (remaining === null || remaining < 0) {
    return { ok: false, code: 'refresh_unknown', reason: '不知道剩余刷新机会，无法判断是否值得刷新', warnings };
  }


  const thr = { ...DEFAULT_THRESHOLDS, ...(options.thresholds || {}) };
  // 反事实钩子（可选）：scoreOf(candidate, board) 返回本题对这张卡的 { upside, safety } 评估。
  // 没给就用候选自带的二维收益。实验用，用来演示“换装备/换已选 → 建议会变”。
  const scored = candidates.map((c) => {
    const got = typeof options.scoreOf === 'function' ? options.scoreOf(c, board) : c;
    if (num(got)) return { ...c, upside: got, safety: got };
    return { ...c, upside: got?.upside, safety: got?.safety };
  });
  if (scored.some(c => !num(c.upside) || !num(c.safety))) {
    return { ok: false, code: 'score_unknown', reason: '候选收益缺失', warnings };
  }
  const rec = chooseRecommendation(scored, thr);
  const pool = eligiblePool(board, scored);
  const gain = remaining > 0 && pool ? expectedGain(board, scored, pool) : null;
  if (remaining > 0 && !gain) warnings.push('卡池、收益或机会成本证据不足，不展示概率。');
  return {
    ok: true, confidence: rec.kind, recommendation: rec.picks,
    refresh: adviceOnRefresh({ remaining, gain }),
    knownPool: pool !== null, probability: gain, warnings, experiment: true,
  };
}

function eligiblePool(board, scored) {
  const pool = board.pool;
  if (pool?.weightsKnown !== true || !Array.isArray(board.chosen)) return null;
  const cards = pool.optionalPool === undefined ? pool.cards : pool.optionalPool;
  if (!Array.isArray(cards)) return null;
  const held = new Set(scored.map(c => c.cardId));
  for (const c of board.chosen) {
    const id = typeof c === 'string' ? c : c?.key ?? c?.cardId ?? c?.id;
    if (!id) return null;
    held.add(id);
  }
  const eligible = cards.filter(c => !held.has(c?.cardId));
  if (!eligible.length || eligible.some(c => !c?.cardId || !num(c.weight) || c.weight <= 0 || !num(c.expected))) return null;
  return eligible;
}

function chooseRecommendation(scored, thr) {
  const eligible = scored.filter((c) => c.upside >= thr.floor && c.safety >= thr.floor);
  if (eligible.length === 0) {
    // 全部低于门槛 → 只做单推兜底，不称“值得”
    const top = [...scored].sort((a, b) => b.upside + b.safety - (a.upside + a.safety))[0];
    return { kind: CONFIDENCE.SINGLE, picks: [{ ...top, stance: '默认单推' }] };
  }

  const byUpside = [...eligible].sort((a, b) => b.upside - a.upside)[0];
  const bySafety = [...eligible].sort((a, b) => b.safety - a.safety)[0];

  // 真分歧：两个维度分别由不同候选领先，且都过门槛、差距明显、不是同一张。
  if (byUpside.cardId !== bySafety.cardId) {
    const upLead = byUpside.upside - bySafety.upside;
    const safeLead = bySafety.safety - byUpside.safety;
    const distinct = upLead > thr.splitGap && safeLead > thr.splitGap;
    if (distinct) {
      return {
        kind: CONFIDENCE.SPLIT,
        picks: [
          { ...byUpside, stance: '上限' },
          { ...bySafety, stance: '稳健' },
        ],
      };
    }
  }

  // 其余：单推。综合分 = upside + safety，同分保留输入顺序。
  const sorted = [...eligible].sort((a, b) => b.upside + b.safety - (a.upside + a.safety));
  const top = sorted[0];
  return { kind: CONFIDENCE.SINGLE, picks: [{ ...top, stance: '默认单推' }] };
}

function adviceOnRefresh({ remaining, gain }) {
  if (!remaining) return { action: REFRESH_ACTION.PICK_NOW, remaining, reason: '没有剩余刷新机会。' };
  if (!gain) return { action: REFRESH_ACTION.INSUFFICIENT_INFO, remaining, reason: '缺少完整卡池、收益或机会成本。' };
  return { action: REFRESH_ACTION.EVALUATE, remaining, reason: '仅按合成输入比较单次刷新净收益。' };
}

function expectedGain(board, scored, pool) {
  const { remaining, opportunityCost } = board.refresh;
  const cost = num(opportunityCost) ? opportunityCost : opportunityCost?.[remaining];
  if (!num(cost) || cost < 0) return null;
  const total = pool.reduce((sum, c) => sum + c.weight, 0);
  if (!num(total)) return null;
  const scores = scored.map(c => c.upside + c.safety);
  const currentScore = Math.max(...scores);
  const bySlot = scored.map(({ slotId }, index) => {
    const retained = Math.max(...scores.filter((_, i) => i !== index));
    const expectedAfterRefresh = pool.reduce((sum, c) =>
      sum + (c.weight / total) * Math.max(retained, c.expected), 0);
    return { slotId, expectedAfterRefresh, expectedNetGain: expectedAfterRefresh - currentScore - cost };
  });
  if (bySlot.some(s => !num(s.expectedNetGain))) return null;
  const best = bySlot.reduce((a, b) => a.expectedNetGain >= b.expectedNetGain ? a : b);
  return { currentScore, opportunityCost: cost, bySlot, ...best, note: '合成单次刷新期望，非真实概率。' };
}

export default analyzeBoard;