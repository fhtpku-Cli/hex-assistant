import test from 'node:test';
import assert from 'node:assert/strict';
import { analyzeBoard, CONFIDENCE, REFRESH_ACTION } from './refresh-analysis.mjs';
import { C } from './fixtures.mjs';

function baseBoard(over = {}) {
  return {
    status: 'ready',
    candidates: [C.swallow, C.fuel, C.loop],
    chosen: [],
    equipment: [],
    refresh: { total: 2, used: 0, remaining: 2, opportunityCost: 0 },
    ...over,
  };
}

test('卡池未知：不给概率，给出 insufficient_info', () => {
  const r = analyzeBoard(baseBoard());
  assert.equal(r.ok, true);
  assert.equal(r.knownPool, false);
  assert.equal(r.probability, null);
  assert.equal(r.refresh.action, REFRESH_ACTION.INSUFFICIENT_INFO);
  assert.ok(r.warnings.some((w) => w.includes('概率')));
  assert.equal(r.experiment, true);
});

test('剩余刷新机会为 0：pick_now', () => {
  const r = analyzeBoard(baseBoard({ refresh: { total: 2, used: 2, remaining: 0 } }));
  assert.equal(r.refresh.action, REFRESH_ACTION.PICK_NOW);
  assert.equal(r.refresh.remaining, 0);
});

test('普通情况 → 单推最高分', () => {
  const r = analyzeBoard(baseBoard());
  assert.equal(r.confidence, CONFIDENCE.SINGLE);
  assert.equal(r.recommendation.length, 1);
});

test('真分歧：两维各自领先、都过门槛、差距明显 → 双推（上限 / 稳健）', () => {
  const cands = [
    { slotId: 'a', cardId: 'card-a', label: '甲', upside: 5, safety: 2 },
    { slotId: 'b', cardId: 'card-b', label: '乙', upside: 2, safety: 5 },
  ];
  const r = analyzeBoard(baseBoard({ candidates: cands }));
  assert.equal(r.confidence, CONFIDENCE.SPLIT);
  assert.equal(r.recommendation.length, 2);
  assert.deepEqual(r.recommendation.map((p) => p.stance), ['上限', '稳健']);
});

test('同向同分不是分歧 → 单推', () => {
  const cands = [
    { slotId: 'a', cardId: 'card-a', label: '甲', upside: 2, safety: 2 },
    { slotId: 'b', cardId: 'card-b', label: '乙', upside: 2, safety: 2 },
  ];
  const r = analyzeBoard(baseBoard({ candidates: cands }));
  assert.equal(r.confidence, CONFIDENCE.SINGLE);
  assert.equal(r.recommendation.length, 1);
});

test('两张都差（低于门槛）→ 单推，不称双推', () => {
  const cands = [
    { slotId: 'a', cardId: 'card-a', label: '甲', upside: 0, safety: 0 },
    { slotId: 'b', cardId: 'card-b', label: '乙', upside: 0, safety: 0 },
  ];
  const r = analyzeBoard(baseBoard({ candidates: cands }));
  assert.equal(r.confidence, CONFIDENCE.SINGLE);
});

test('一张过门槛一张不过（陪跑）→ 单推', () => {
  const cands = [
    { slotId: 'a', cardId: 'card-a', label: '甲', upside: 5, safety: 4 },
    { slotId: 'b', cardId: 'card-b', label: '乙', upside: 0, safety: 1 },
  ];
  const r = analyzeBoard(baseBoard({ candidates: cands }));
  assert.equal(r.confidence, CONFIDENCE.SINGLE);
});

test('两维差距不够明显 → 不双推', () => {
  const cands = [
    { slotId: 'a', cardId: 'card-a', label: '甲', upside: 3, safety: 2.2 },
    { slotId: 'b', cardId: 'card-b', label: '乙', upside: 2.2, safety: 3 },
  ];
  // upLead = 0.8 < splitGap 1
  const r = analyzeBoard(baseBoard({ candidates: cands }));
  assert.equal(r.confidence, CONFIDENCE.SINGLE);
});

test('只有完整可信权重时才做期望净提升分析', () => {
  const r = analyzeBoard(baseBoard({
    pool: {
      weightsKnown: true,
      cards: [
        { cardId: 'card-a', weight: 1, expected: 3 },
        { cardId: 'card-b', weight: 2, expected: 5 },
      ],
    },
  }));
  assert.equal(r.knownPool, true);
  assert.ok(r.probability);
  assert.equal(typeof r.probability.expectedNetGain, 'number');
  assert.equal(r.refresh.action, REFRESH_ACTION.EVALUATE);
});

test('权重不完整（总权重 0）→ 不给概率', () => {
  const r = analyzeBoard(baseBoard({ pool: { weightsKnown: true, cards: [{ cardId: 'x', weight: 0 }] } }));
  assert.equal(r.probability, null);
  assert.equal(r.knownPool, false);
});

test('期待中的概率不包含已在手的卡', () => {
  const r = analyzeBoard(baseBoard({
    chosen: [{ key: 'card-a' }],
    pool: {
      weightsKnown: true,
      cards: [
        { cardId: 'card-a', weight: 1, expected: 3 },
        { cardId: 'card-b', weight: 2, expected: 5 },
      ],
    },
  }));
  assert.equal(r.probability.expectedAfterRefresh, 5); // 已选的 card-a(3) 被剔除
});

test('状态未就绪 / 缺刷新机会 / 无候选 → 拒绝给结论', () => {
  assert.equal(analyzeBoard({ ...baseBoard(), status: 'paused' }).ok, false);
  assert.equal(analyzeBoard({ ...baseBoard(), status: 'paused' }).code, 'not_ready');
  assert.equal(analyzeBoard(baseBoard({ refresh: {} })).code, 'refresh_unknown');
  assert.equal(analyzeBoard(baseBoard({ candidates: [] })).code, 'no_candidates');
});

test('反事实：已选改变 → 推荐候选改变（用 scoreOf 钩子）', () => {
  const cands = [
    { slotId: 'a', cardId: 'card-a', label: '甲', upside: 2, safety: 2 },
    { slotId: 'b', cardId: 'card-b', label: '乙', upside: 4, safety: 1 },
  ];
  // 反事实打分：已选里有 card-b 时，card-a 的收益被抬高（示例假设）。
  const scoreOf = (c, board) => ({
    upside: c.upside + (board.chosen.some((x) => (x.key ?? x) === 'card-b') && c.cardId === 'card-a' ? 5 : 0),
    safety: c.safety,
  });
  const before = analyzeBoard(baseBoard({ candidates: cands }), { scoreOf });
  const after = analyzeBoard(baseBoard({ candidates: cands, chosen: [{ key: 'card-b' }] }), { scoreOf });
  assert.equal(before.recommendation[0].cardId, 'card-b');
  assert.equal(after.recommendation[0].cardId, 'card-a');
});

test('反事实：装备改变 → 推荐候选改变（用 scoreOf 钩子）', () => {
  const cands = [
    { slotId: 'a', cardId: 'card-a', label: '甲', upside: 3, safety: 2 },
    { slotId: 'b', cardId: 'card-b', label: '乙', upside: 2, safety: 2 },
  ];
  const scoreOf = (c, board) => c.upside + (board.equipment.includes('eq-boots') ? (c.cardId === 'card-b' ? 5 : 0) : 0);
  const a = analyzeBoard(baseBoard({ candidates: cands }), { scoreOf });
  const b = analyzeBoard(baseBoard({ candidates: cands, equipment: ['eq-boots'] }), { scoreOf });
  assert.equal(a.recommendation[0].cardId, 'card-a');
  assert.equal(b.recommendation[0].cardId, 'card-b');
});

test('反事实：剩余刷新机会不同 → action 不同', () => {
  const a = analyzeBoard(baseBoard({ refresh: { total: 3, used: 1, remaining: 2 } }));
  const b = analyzeBoard(baseBoard({ refresh: { total: 3, used: 3, remaining: 0 } }));
  assert.notEqual(a.refresh.action, b.refresh.action);
});

test('逐槽刷新保留其余最优卡，过滤在手卡，机会成本随次数变化', () => {
  const cards = [
    { cardId: 'low', weight: 3, expected: 1 },
    { cardId: 'high', weight: 1, expected: 10 },
    ...['a', 'b', 'c', 'd', C.swallow.cardId, C.fuel.cardId].map(cardId => ({ cardId, weight: 99, expected: 99 })),
  ];
  const board = baseBoard({
    candidates: [C.fuel, { ...C.swallow, upside: 6 }],
    chosen: ['a', { key: 'b' }, { id: 'c' }, { cardId: 'd' }],
    refresh: { remaining: 2, opportunityCost: { 2: 0.25, 1: 1 } },
    pool: { weightsKnown: true, cards },
  });
  for (const optionalPool of [undefined, cards]) {
    board.pool.optionalPool = optionalPool;
    const gain = analyzeBoard(board).probability;
    assert.equal(gain.currentScore, 8);
    assert.equal(gain.slotId, C.fuel.slotId);
    assert.deepEqual(gain.bySlot.map(s => s.expectedAfterRefresh), [8.5, 5.5]);
    assert.deepEqual(gain.bySlot.map(s => s.expectedNetGain), [0.25, -2.75]);
  }
  board.refresh.remaining = 1;
  assert.equal(analyzeBoard(board).probability.expectedNetGain, -0.5);
  board.refresh.remaining = 0;
  assert.equal(analyzeBoard(board).probability, null);
});

test('权重、收益、机会成本、状态缺失时不补数', () => {
  const card = { cardId: 'x', weight: 1, expected: 0 };
  const pool = { weightsKnown: true, cards: [card] };
  for (const patch of [{ weight: undefined }, { weight: -1 }, { expected: undefined }, { expected: NaN }]) {
    const cards = [card, { ...card, cardId: 'y', ...patch }];
    assert.equal(analyzeBoard(baseBoard({ pool: { ...pool, cards } })).probability, null);
  }
  for (const opportunityCost of [undefined, -1, { 1: 1 }]) {
    const r = analyzeBoard(baseBoard({ pool, refresh: { remaining: 2, opportunityCost } }));
    assert.equal(r.refresh.action, REFRESH_ACTION.INSUFFICIENT_INFO);
    assert.equal(r.probability, null);
  }
  assert.equal(analyzeBoard(baseBoard({ pool, chosen: ['x'] })).probability, null);
  assert.equal(analyzeBoard(baseBoard({ candidates: [{ ...C.fuel, safety: undefined }] })).ok, false);
  for (const status of [undefined, null, '']) assert.equal(analyzeBoard(baseBoard({ status })).code, 'not_ready');
});