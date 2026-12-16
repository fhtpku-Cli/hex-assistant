import test from 'node:test';
import assert from 'node:assert/strict';
import { createStateMachine, STATUS, RESET_REASONS } from './state-machine.mjs';
import {
  SESSION_A, SESSION_B, C,
  roundOneFrame, steadyFrames, chosenSwallow, disappearOnlyFrame,
  reconnectingFrame, nextGameFrame, leftGameFrame, roundTwoFrames,
} from './fixtures.mjs';

test('没有会话时是 needs_session；帧里带 session 可自动绑定', () => {
  const m = createStateMachine();
  assert.equal(m.state.status, STATUS.NEEDS_SESSION);
  const s = m.ingest(roundOneFrame(1));
  assert.equal(s.status, STATUS.COLLECTING);
  assert.deepEqual(s.session, SESSION_A);
});

test('bindSession 后进入 collecting', () => {
  const m = createStateMachine();
  const s = m.bindSession(SESSION_A);
  assert.equal(s.status, STATUS.COLLECTING);
  assert.deepEqual(s.session, SESSION_A);
});

test('第一轮：无已选也可以 READY（全部 3 槽稳定后）', () => {
  const m = createStateMachine({ stableFrames: 3 });
  m.bindSession(SESSION_A);
  let s = m.ingest(roundOneFrame(1));
  assert.equal(s.status, STATUS.COLLECTING);
  s = m.ingest(roundOneFrame(2));
  assert.equal(s.status, STATUS.COLLECTING);
  s = m.ingest(roundOneFrame(3));
  assert.equal(s.status, STATUS.READY);
  assert.deepEqual(s.stable, { 'slot-1': 'card-swallow', 'slot-2': 'card-fuel', 'slot-3': 'card-loop' });
  assert.equal(s.chosen.length, 0);
});

test('只有部分槽稳定时不能 READY（不能只看有 stable 就过）', () => {
  const m = createStateMachine({ stableFrames: 3 });
  m.bindSession(SESSION_A);
  m.ingest(roundOneFrame(1));
  m.ingest(roundOneFrame(2));
  const f3 = roundOneFrame(3);
  f3.candidates = [C.swallow, C.fuel]; // 少一个槽 → 本轮不完整
  const s = m.ingest(f3);
  assert.notEqual(s.status, STATUS.READY);
  assert.equal(Object.keys(s.stable).length, 2);
});

test('候选需要连续 stableFrames 帧同一张卡才采信（去抖）', () => {
  const m = createStateMachine({ stableFrames: 3 });
  m.bindSession(SESSION_A);
  let s = m.ingest(roundOneFrame(1));
  assert.deepEqual(s.stable, {});
  s = m.ingest(roundOneFrame(2));
  assert.deepEqual(s.stable, {});
  s = m.ingest(roundOneFrame(3));
  assert.equal(s.stable['slot-1'], 'card-swallow');
});

test('候选跳变会重新累计，不会把不稳定的卡当结论', () => {
  const m = createStateMachine({ stableFrames: 3 });
  m.bindSession(SESSION_A);
  m.ingest(roundOneFrame(1));
  m.ingest(roundOneFrame(2));
  const f = roundOneFrame(3);
  f.candidates = [{ ...C.swallow, cardId: 'card-other' }, C.fuel, C.loop];
  const s = m.ingest(f);
  assert.equal(s.slots['slot-1'].cardId, 'card-other');
  assert.equal(s.slots['slot-1'].seenFrames, 1);
  assert.equal(s.stable['slot-1'], undefined);
  assert.notEqual(s.status, STATUS.READY);
});

test('重复/倒退的旧帧不补足去抖', () => {
  const m = createStateMachine({ stableFrames: 3 });
  m.bindSession(SESSION_A);
  m.ingest(roundOneFrame(1));
  m.ingest(roundOneFrame(2));
  // 重复把 frameId=2 的旧帧再喂一次，不能算成第 3 帧
  const s = m.ingest(roundOneFrame(2));
  assert.equal(s.slots['slot-1'].seenFrames, 2);
  assert.notEqual(s.status, STATUS.READY);
});

test('只有明确正向已选证据才算已选；候选消失不算已选', () => {
  const m = createStateMachine({ stableFrames: 3 });
  m.bindSession(SESSION_A);
  steadyFrames(3).forEach((f) => m.ingest(f));
  // 第一轮就 READY；接下来是“候选消失”的帧，没有正证据 → 不算已选
  let s = m.ingest(disappearOnlyFrame(4));
  assert.equal(s.chosen.length, 0);
  s = m.ingest(chosenSwallow(5));
  assert.equal(s.chosen.length, 1);
  assert.equal(s.chosen[0].name, '吞噬灵魂');
  assert.equal(s.chosen[0].evidence, 'chosen-confirm');
});

test('伪造的已选证据（confirmed 不是 true / kind 不对）被拒绝', () => {
  const m = createStateMachine({ stableFrames: 1, expectedSlots: 3 });
  m.bindSession(SESSION_A);
  const f = roundOneFrame(1);
  f.chosenEvidence = [
    { kind: 'chosen-confirm', confirmed: false, id: 'x', name: '假已选' },
    { kind: 'guess', confirmed: true, id: 'y', name: '猜测' },
    { kind: 'chosen-confirm', confirmed: true },
  ];
  const s = m.ingest(f);
  assert.equal(s.chosen.length, 0);
});

test('第一轮已选后（expectedChosenCount=0 不再匹配）→ 不再是 ready；advanceRound 后才进入下一轮', () => {
  const m = createStateMachine({ stableFrames: 3 });
  m.bindSession(SESSION_A);
  steadyFrames(3).forEach((f) => m.ingest(f));
  assert.equal(m.state.status, STATUS.READY);
  const s = m.ingest(chosenSwallow(4));
  assert.equal(s.chosen.length, 1);
  assert.notEqual(s.status, STATUS.READY); // 已选数变成 1，本轮期望 0
  const r2 = m.advanceRound();
  assert.equal(r2.round, 2);
  assert.deepEqual(r2.stable, {}); // 槽作废，要重新去抖
  assert.notEqual(r2.status, STATUS.READY);
});

test('第二轮：继承已选（expectedChosenCount=1），新 3 槽稳定后才 READY', () => {
  const m = createStateMachine({ stableFrames: 3 });
  m.bindSession(SESSION_A);
  steadyFrames(3).forEach((f) => m.ingest(f));
  m.ingest(chosenSwallow(4));
  m.advanceRound();
  let s;
  // 只喂 2 帧 → 还没全稳定
  roundTwoFrames(2, 20).forEach((f) => { s = m.ingest(f); });
  assert.notEqual(s.status, STATUS.READY);
  s = m.ingest({ ...roundTwoFrames(1, 22)[0] });
  assert.equal(s.status, STATUS.READY);
  assert.equal(s.chosen.length, 1); // 已选跨轮继承
});

test('第二轮若旧轮残留的 stable 仍在 → 不能提前 READY（advanceRound 已清空槽）', () => {
  const m = createStateMachine({ stableFrames: 3 });
  m.bindSession(SESSION_A);
  steadyFrames(3).forEach((f) => m.ingest(f));
  m.ingest(chosenSwallow(4));
  const r2 = m.advanceRound();
  assert.equal(Object.keys(r2.stable).length, 0);
  assert.equal(r2.slots['slot-1'], undefined);
  assert.notEqual(r2.status, STATUS.READY);
});

test('重连信息不完整 → paused 并清空证据，不沿用旧结论', () => {
  const m = createStateMachine({ stableFrames: 3 });
  m.bindSession(SESSION_A);
  steadyFrames(3).forEach((f) => m.ingest(f));
  assert.equal(m.state.status, STATUS.READY);
  const s = m.ingest(reconnectingFrame(4));
  assert.equal(s.status, STATUS.PAUSED);
  assert.equal(s.pausedReason, 'connection_not_ok');
  assert.equal(s.chosen.length, 0);
  assert.deepEqual(s.slots, {});
  assert.equal(s.refresh.remaining, null);
});

test('暂停后恢复正常帧：必须重新积累证据，不直接沿用暂停前的结论', () => {
  const m = createStateMachine({ stableFrames: 3 });
  m.bindSession(SESSION_A);
  steadyFrames(3).forEach((f) => m.ingest(f));
  assert.equal(m.state.status, STATUS.READY);
  m.ingest(reconnectingFrame(4));
  const s = m.ingest(roundOneFrame(5));
  assert.notEqual(s.status, STATUS.READY);
});

test('退局清空全部状态', () => {
  const m = createStateMachine({ stableFrames: 3 });
  m.bindSession(SESSION_A);
  steadyFrames(3).forEach((f) => m.ingest(f));
  const s = m.ingest(leftGameFrame(5));
  assert.equal(s.status, STATUS.ENDED);
  assert.equal(s.endedReason, RESET_REASONS.LEFT_GAME);
  assert.equal(s.chosen.length, 0);
  assert.deepEqual(s.slots, {});
  assert.deepEqual(s.session, null);
});

test('退局后不收新帧，必须重新 bindSession', () => {
  const m = createStateMachine({ stableFrames: 3 });
  m.bindSession(SESSION_A);
  m.ingest(leftGameFrame(1));
  const s = m.ingest(roundOneFrame(2));
  assert.equal(s.status, STATUS.ENDED);
  assert.equal(s.chosen.length, 0);
});

test('换局（gameId 变）→ 清空，不串局', () => {
  const m = createStateMachine({ stableFrames: 3 });
  m.bindSession(SESSION_A);
  steadyFrames(3).forEach((f) => m.ingest(f));
  assert.equal(m.state.status, STATUS.READY);
  const s = m.ingest(nextGameFrame(10));
  assert.equal(s.session.gameId, 'demo-game-2');
  assert.equal(s.chosen.length, 0);
  assert.equal(s.slots['slot-4'].cardId, 'card-phantom');
  assert.equal(s.status, STATUS.COLLECTING);
});

test('bindSession 换局也清空旧局证据', () => {
  const m = createStateMachine({ stableFrames: 3 });
  m.bindSession(SESSION_A);
  steadyFrames(3).forEach((f) => m.ingest(f));
  const s = m.bindSession(SESSION_B);
  assert.equal(s.session.gameId, 'demo-game-2');
  assert.equal(s.chosen.length, 0);
  assert.equal(s.status, STATUS.COLLECTING);
});

test('换局后轮次期望回到默认：不会把上一轮的 expectedChosenCount 带进新局', () => {
  const m = createStateMachine({ stableFrames: 3 });
  m.bindSession(SESSION_A);
  steadyFrames(3).forEach((f) => m.ingest(f));
  m.ingest(chosenSwallow(4));
  m.advanceRound();
  assert.equal(m.state.round, 2);
  // 换到另一个 gameId → 期望回到第一轮
  const s = m.ingest(nextGameFrame(30));
  assert.equal(s.chosen.length, 0);
  assert.notEqual(s.status, STATUS.READY);
  // 新局 3 帧同批候选 → 0 个已选也可以 READY（第一轮口径）
  let s2;
  for (let i = 0; i < 3; i++) s2 = m.ingest({ ...nextGameFrame(31 + i) });
  assert.equal(s2.status, STATUS.READY);
});

test('无确认、跳轮、重复推进、重连或退局均不能推进轮次', () => {
  const m = createStateMachine({ stableFrames: 1 });
  assert.equal(m.advanceRound().status, STATUS.NEEDS_SESSION);
  m.ingest(roundOneFrame());
  assert.equal(m.advanceRound().round, 1);
  m.ingest(disappearOnlyFrame(2));
  assert.equal(m.advanceRound().round, 1);
  m.ingest(chosenSwallow(3));
  assert.equal(m.advanceRound(3).round, 1);
  assert.equal(m.advanceRound().round, 2);
  assert.equal(m.advanceRound().round, 2);
  m.ingest(reconnectingFrame(4));
  assert.equal(m.advanceRound().status, STATUS.PAUSED);
  m.ingest(roundOneFrame(5));
  assert.equal(m.advanceRound().round, 2);
  m.leaveGame();
  assert.equal(m.advanceRound().status, STATUS.ENDED);
});
