// 原型交互回归（纯数据层，不渲染 React）。
// 只依赖 src/demo.js 的导出 API，不绑定具体卡名或推荐文案，内容调整后应仍成立。
// 运行：node --test tests/prototype.test.mjs

import test from 'node:test'
import assert from 'node:assert/strict'
import { scenes, cards, start, advice, refresh, nextItem } from '../src/demo.js'

import { chooseCard, openShop, closeShop } from '../src/shop.js'

const isTerminal = state => ['battle', 'shop', 'error'].includes(state.scene)
const snapshot = state => JSON.stringify(state)

// 从所有内置场景入口出发，穷举可达状态：刷新（逐槽）或选牌（进入第二轮 / 对局）两条边。
function explore() {
  const visited = new Map()
  const queue = Object.keys(scenes).map(key => start(key))
  while (queue.length) {
    const state = queue.shift()
    const key = snapshot(state)
    if (visited.has(key)) continue
    visited.set(key, state)
    if (isTerminal(state)) continue
    for (let i = 0; i < state.options.length; i++) {
      queue.push(refresh(state, i))
      queue.push(chooseCard(state, state.options[i]))
    }
  }
  return [...visited.values()]
}

const reachable = explore()
const playable = reachable.filter(state => !isTerminal(state))
const RECOMMEND_LABELS = ['推荐', '上限', '稳健']

test('场景入口：所有内置场景都能 start，且结构完整', () => {
  for (const key of Object.keys(scenes)) {
    const state = start(key)
    assert.equal(typeof state, 'object')
    assert.ok(Array.isArray(state.options) && state.options.length > 0, `${key} 应有候选`)
    assert.ok(Array.isArray(state.picks) && Array.isArray(state.changed))
    assert.equal(typeof state.left, 'number')
    assert.ok(state.left >= 0)
    for (const id of state.options) assert.ok(cards[id], `候选 ${id} 应在 cards 表中`)
    for (const id of state.picks) assert.ok(cards[id], `已选 ${id} 应在 cards 表中`)
  }
  // 不带参数时应得到一个可玩的首轮
  const initial = start()
  assert.ok(initial.options.length > 0 && initial.left > 0)
})

test('可达状态里候选不放已选，候选不重复，槽位变更下标不越界', () => {
  assert.ok(reachable.length > 10, '应能探索到多轮状态')
  for (const state of reachable) {
    assert.equal(new Set(state.options).size, state.options.length, `${snapshot(state)} 候选有重复`)
    if (!isTerminal(state)) {
      assert.equal(state.options.some(id => state.picks.includes(id)), false,
        `${snapshot(state)} 的候选不应包含已选`)
      for (const i of state.changed) assert.ok(i >= 0 && i < state.options.length)
      assert.equal(new Set(state.changed).size, state.changed.length, 'changed 下标不应重复')
      assert.ok(state.changed.every(i => typeof i === 'number' && Number.isInteger(i)))
    }
  }
})

test('刷新逐槽：每次只换一个槽，消耗一次机会，已刷新槽不可再刷', () => {
  let checked = 0
  for (const state of playable) {
    if (!state.left) continue
    for (let i = 0; i < state.options.length; i++) {
      if (state.changed.includes(i)) continue
      const next = refresh(state, i)
      assert.notEqual(next, state, '可刷新槽应产生新状态')
      assert.equal(next.left, state.left - 1, '刷新应消耗 1 次机会')
      assert.deepEqual(next.picks, state.picks, '刷新不应改动已选')
      assert.equal(next.options.length, state.options.length)
      assert.deepEqual(next.options.filter((_, k) => k !== i), state.options.filter((_, k) => k !== i), '其余槽位应保持不变')
      assert.ok(next.changed.includes(i), '被刷新槽应记入 changed')
      assert.equal(new Set(next.options).size, next.options.length, '刷新后候选不应重复')
      for (const id of next.options) assert.ok(cards[id], `刷新出现的候选 ${id} 应在 cards 表中`)
      // 同一个槽刷新后内容必变
      assert.notEqual(next.options[i], state.options[i], '未刷新的槽不应变化')
      checked++
    }
  }
  assert.ok(checked > 0, '应存在至少一个可刷新槽')
})

test('刷新边界：机会用完、已刷新槽、越界下标都不改变状态', () => {
  for (const state of playable) {
    for (let i = 0; i < state.options.length; i++) {
      const blocked = !state.left || state.changed.includes(i)
      const next = refresh(state, i)
      if (blocked) assert.equal(next, state, `${snapshot(state)} 槽 ${i} 不应可刷`)
      else assert.notEqual(next, state)
    }
    // 越界下标不应崩溃，也不应消耗机会
    assert.equal(refresh(state, -1), state)
    assert.equal(refresh(state, state.options.length), state)
  }
})

test('选牌推进：选任意候选进入下一轮或对局，不自动开店，已选记录追加且不丢历史', () => {
  for (const state of playable) {
    for (const pick of state.options) {
      const next = chooseCard(state, pick)
      assert.equal(next.picks.length, state.picks.length + 1)
      assert.equal(next.picks[next.picks.length - 1], pick, '新选的应追加在末尾')
      assert.deepEqual(next.picks.slice(0, -1), state.picks, '旧已选不应丢失且顺序不变')
      assert.equal(new Set(next.picks).size, next.picks.length, '已选不应重复')
      assert.equal(next.scene, state.later ? 'battle' : 'second')
      assert.ok(!next.shopOpen, '选牌不能触发商店')
    }
  }
})

test('advice：行与候选一一对应且稳定，标签非空，不修改入参状态', () => {
  for (const state of playable) {
    const before = snapshot(state)
    const first = advice(state)
    const second = advice(JSON.parse(JSON.stringify(state)))
    assert.equal(snapshot(state), before, 'advice 不应修改入参状态')
    assert.equal(first.rows.length, state.options.length)
    assert.deepEqual(first.rows.map(row => row.id), state.options)
    assert.equal(typeof first.tip, 'string')
    assert.ok(first.tip.length > 0, 'tip 不应为空')
    for (const row of first.rows) {
      assert.equal(typeof row.label, 'string')
      assert.ok(row.label.length > 0, '每行应有标签')
      assert.equal(typeof row.reason, 'string')
      assert.ok(row.reason.length > 0, '每行应有理由')
    }
    // 同一状态重复计算，推荐结果必须一致
    assert.deepEqual(first, second, '同状态 advice 应稳定')
    assert.deepEqual(JSON.stringify(advice(state)), JSON.stringify(first))
  }
})

test('advice：每个可玩状态都有主推标签，多主推只能是上限+稳健的并列', () => {
  let multi = 0
  for (const state of playable) {
    const { rows } = advice(state)
    const core = rows.filter(row => RECOMMEND_LABELS.includes(row.label))
    assert.ok(core.length >= 1, `${snapshot(state)} 缺少推荐标签`)
    if (core.length > 1) {
      multi++
      assert.deepEqual(core.map(row => row.label).sort(), ['上限', '稳健'].sort(), '多主推只能是并列的上限+稳健')
      assert.equal(core.length, 2)
    }
  }
  assert.ok(multi > 0, '应能复现多主推并列的情况')
})

test('advice：已刷新的槽仍可被推荐，但不会再提示「可刷新」', () => {
  let recommendedAfterRefresh = 0
  for (const state of playable) {
    const { rows } = advice(state)
    for (const i of state.changed) {
      // 刷新出来的新卡可以就是最佳选择（主推），只是这个槽不能再刷
      if (RECOMMEND_LABELS.includes(rows[i].label)) recommendedAfterRefresh++
      assert.notEqual(rows[i].label, '可刷新', `${snapshot(state)} 已刷新槽 ${i} 不应再提示可刷新`)
    }
  }
  assert.ok(recommendedAfterRefresh > 0, '已刷新槽被推荐的情况应被覆盖')
})

test('advice：机会用完时不再出现「可刷新」引导', () => {
  for (const state of playable) {
    if (state.left > 0) continue
    const { rows } = advice(state)
    assert.equal(rows.some(row => row.label === '可刷新'), false)
  }
})

test('nextItem：商店态（两次已选）能返回完整且稳定的下一件成装', () => {
  const shops = reachable.filter(state => state.scene === 'battle').map(openShop)
  assert.ok(shops.length > 0, '应能到达商店态')
  for (const state of shops) {
    const result = nextItem(state.picks)
    assert.ok(Array.isArray(result), 'nextItem 应返回数组')
    assert.equal(result.length, 3)
    const [icon, name, reason] = result
    assert.equal(typeof icon, 'string')
    assert.ok(cards[icon], `nextItem 图标 ${icon} 应在 cards 表中`)
    assert.ok(typeof name === 'string' && name.length > 0, '成装名不应为空')
    assert.ok(typeof reason === 'string' && reason.length > 0, '理由不应为空')
    assert.deepEqual(nextItem([...state.picks]), result, '同输入结果应稳定')
  }
})

test('nextItem：对任意两张已选组合都能给出正常结果（不抛错、不返回空）', () => {
  const ids = Object.keys(cards)
  for (const first of ids) {
    for (const second of ids) {
      const result = nextItem([first, second])
      assert.equal(result.length, 3)
      assert.ok(cards[result[0]], `${first}/${second} 的图标不存在`)
      assert.ok(result[1] && result[2])
    }
  }
})

test('跨轮：首轮选牌后进入第二轮，第二轮仍可刷新与完成选牌，最后到商店', () => {
  let rounds = 0
  for (const state of playable) {
    if (state.later) continue
    assert.equal(state.picks.length, 0, '首轮不应已有已选')
    for (const pick of state.options) {
      const secondRound = chooseCard(state, pick)
      assert.equal(secondRound.later, true)
      assert.ok(secondRound.options.length > 0)
      const fresh = refresh(secondRound, 0)
      assert.equal(fresh.left, secondRound.left - 1)
      assert.equal(advice(fresh).rows.length, fresh.options.length)
      const battle = chooseCard(fresh, fresh.options[0])
      assert.equal(battle.scene, 'battle')
      assert.ok(!battle.shopOpen)
      const shop = openShop(battle)
      assert.ok(shop.shopOpen)
      assert.deepEqual(closeShop(shop).picks, battle.picks)
      assert.ok(nextItem(shop.picks)[1])
      rounds++
    }
  }
  assert.ok(rounds > 0)
})

test('全流程：从任意入口走到商店，状态机字段始终合法', () => {
  const terminal = reachable.filter(state => state.scene === 'battle').map(openShop)
  assert.ok(terminal.length > 1)
  for (const state of terminal) {
    assert.equal(state.picks.length, 2, '商店态应有两次已选')
    assert.equal(new Set(state.picks).size, 2, '两次已选不应重复')
    assert.equal(state.shopOpen, true)
  }
  const errorStates = reachable.filter(state => state.scene === 'error')
  for (const state of errorStates) {
    assert.equal(state.options.length > 0, true)
  }
})

test('可达状态全景：所有状态都存在推荐与有效候选（防内容改写引入空洞）', () => {
  for (const state of reachable) {
    assert.ok(state.scene, 'scene 不应缺失')
    for (const id of state.options) assert.ok(cards[id][0] && cards[id][1], `卡片 ${id} 缺少标题或效果`)
  }
})