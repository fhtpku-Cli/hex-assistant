// 端到端合成时序：首轮候选 → 刷新 → 选中 → 第二轮继承（演示用，时序为虚构，不代表真实掉率）。
// 只展示“发生什么、状态机怎么变”，不伪造同品质规则或概率。

import test from 'node:test';
import assert from 'node:assert/strict';
import { createStateMachine, STATUS } from './state-machine.mjs';
import { analyzeBoard, CONFIDENCE, REFRESH_ACTION } from './refresh-analysis.mjs';
import { SESSION_A, C, roundOneFrame, roundTwoFrames } from './fixtures.mjs';

function labelOf(cardId) {
  return Object.values(C).find((c) => c.cardId === cardId)?.label ?? cardId;
}

function boardFrom(state) {
  const candidates = Object.entries(state.stable).map(([slotId, cardId]) => {
    const meta = Object.values(C).find((c) => c.cardId === cardId) ?? {};
    return { slotId, cardId, label: labelOf(cardId), upside: meta.upside, safety: meta.safety };
  });
  return {
    status: state.status,
    candidates,
    chosen: state.chosen,
    equipment: state.equipment,
    refresh: state.refresh,
  };
}

test('端到端：首轮 3 槽去抖 → READY → 单推 → 刷新换候选 → 正向已选 → 第二轮继承', () => {
  const m = createStateMachine({ stableFrames: 3 });
  m.bindSession(SESSION_A);

  let s;
  for (let i = 0; i < 3; i++) s = m.ingest(roundOneFrame(i + 1));
  assert.equal(s.status, STATUS.READY); // 第一轮无需已选
  assert.equal(Object.keys(s.stable).length, 3);

  const a = analyzeBoard(boardFrom(s));
  assert.equal(a.ok, true);
  assert.equal(a.probability, null); // 卡池未知 → 不给概率
  assert.equal(a.refresh.action, REFRESH_ACTION.INSUFFICIENT_INFO);
  assert.equal(a.confidence, CONFIDENCE.SINGLE);

  // 玩家刷新一次：候选换了一批，刷新机会 2 → 1
  const refreshFrame = {
    frameId: 4,
    session: SESSION_A,
    candidates: [C.phantom, C.stand, C.guilt],
    chosenEvidence: [],
    equipment: [],
    refresh: { total: 2, used: 1, remaining: 1 },
    connection: 'ok',
  };
  s = m.ingest(refreshFrame);
  assert.equal(s.refresh.remaining, 1);
  assert.equal(s.stable['slot-4'], undefined); // 新候选要重新去抖
  assert.notEqual(s.status, STATUS.READY);

  for (let i = 0; i < 2; i++) s = m.ingest({ ...refreshFrame, frameId: 5 + i });
  assert.equal(s.stable['slot-4'], 'card-phantom');
  assert.equal(s.status, STATUS.READY);

  // 玩家明确确认选中“虚幻武器”→ 正向证据 → 但已选数变为 1，本轮期望 0 → 不 ready
  s = m.ingest({
    frameId: 8,
    session: SESSION_A,
    candidates: [C.stand, C.guilt],
    chosenEvidence: [{ kind: 'chosen-confirm', confirmed: true, id: 'card-phantom', name: '虚幻武器', slotId: 'slot-4' }],
    equipment: [],
    refresh: { total: 2, used: 1, remaining: 1 },
    connection: 'ok',
  });
  assert.equal(s.chosen[0].name, '虚幻武器');
  assert.notEqual(s.status, STATUS.READY);

  // 进入第二轮：槽清空、期望已选数=1
  const r2 = m.advanceRound();
  assert.equal(r2.round, 2);
  assert.deepEqual(r2.stable, {});

  // 第二轮 3 帧新候选 → 继承已选 → READY
  let s2;
  roundTwoFrames(3, 20, 'card-phantom').forEach((f) => { s2 = m.ingest(f); });
  assert.equal(s2.status, STATUS.READY);
  assert.equal(s2.chosen.length, 1);
  assert.equal(s2.chosen[0].name, '虚幻武器');

  const a2 = analyzeBoard(boardFrom(s2));
  assert.equal(a2.ok, true);
  assert.equal(a2.probability, null);
});

test('端到端：未确认的候选消失不会变成已选，也不 ready', () => {
  const m = createStateMachine({ stableFrames: 3 });
  m.bindSession(SESSION_A);
  for (let i = 0; i < 3; i++) m.ingest(roundOneFrame(i + 1));
  const s = m.ingest({
    frameId: 4, session: SESSION_A,
    candidates: [C.fuel, C.loop],
    chosenEvidence: [], equipment: [],
    refresh: { total: 2, used: 1, remaining: 1 }, connection: 'ok',
  });
  assert.equal(s.chosen.length, 0);
  assert.notEqual(s.status, STATUS.READY); // 只 2 槽，不完整
  assert.equal(analyzeBoard(boardFrom(s)).ok, false);
});