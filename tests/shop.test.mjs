// 商店开关与双轮选牌回归（纯数据层，不渲染 React）。
// 覆盖：双轮选择、商店开关保留原状态、未知状态、已选空/一/二、正常回归。
// 运行：node --test tests/shop.test.mjs
import test from 'node:test'
import assert from 'node:assert/strict'
import { cards, scenes, start, refresh, nextItem } from '../src/demo.js'
import { openShop, closeShop, chooseCard, shopAdvice } from '../src/shop.js'

const snapshot = state => JSON.stringify(state)

test('battle 不是 scenes 入口；scenes 保持原有演示预设', () => {
  assert.equal('battle' in scenes, false, 'battle 不应进入 scenes')
  assert.deepEqual(Object.keys(scenes), ['first', 'refresh', 'second', 'dual', 'shop', 'error'])
  for (const key of Object.keys(scenes)) assert.equal(start(key).scene, key)
})

test('start("shop") 仍是原演示预设：两次已选、可直达', () => {
  const shop = start('shop')
  assert.equal(shop.scene, 'shop')
  assert.equal(shop.later, true)
  assert.deepEqual(shop.picks, ['soul', 'armor'])
  assert.equal(shop.left, 1)
  assert.equal(shop.shopOpen, undefined, 'start 不擅自带 shopOpen，需 UI 显式 openShop 初始化')
})

test('start("battle") 是对局态：默认无 picks，可传已有 picks', () => {
  const battle = start('battle')
  assert.equal(battle.scene, 'battle')
  assert.equal(battle.later, true)
  assert.deepEqual(battle.picks, [])
  assert.ok(Array.isArray(battle.options) && battle.options.length > 0)
  for (const id of battle.options) assert.ok(cards[id])

  const withPicks = start('battle', ['soul', 'shield'])
  assert.equal(withPicks.scene, 'battle')
  assert.deepEqual(withPicks.picks, ['soul', 'shield'])
  assert.deepEqual(withPicks.options.filter(id => withPicks.picks.includes(id)), [])
})

test('chooseCard：首轮进 second，次轮进 battle，两次 picks 全保留且不自动开店', () => {
  const first = start('first')
  const picked = first.options[0]
  const second = chooseCard(first, picked)
  assert.equal(second.scene, 'second')
  assert.equal(second.later, true)
  assert.deepEqual(second.picks, [picked])
  assert.ok(!second.shopOpen)

  const nextPick = second.options[0]
  const battle = chooseCard(second, nextPick)
  assert.equal(battle.scene, 'battle')
  assert.equal(battle.later, true)
  assert.deepEqual(battle.picks, [picked, nextPick])
  assert.equal(battle.picks.length, 2)
  assert.equal(new Set(battle.picks).size, 2)
  assert.ok(!battle.shopOpen, '选完二轮不能自动开店')
  // 进入 battle 不是商店态，不能直接出现成装提示的旗标
  assert.notEqual(battle.scene, 'shop')
})

test('chooseCard：不修改入参状态；未知 id / 非候选原样返回', () => {
  const state = start('first')
  const before = snapshot(state)
  const next = chooseCard(state, state.options[0])
  assert.notEqual(next, state)
  assert.equal(snapshot(state), before, 'chooseCard 不应修改入参')

  assert.equal(chooseCard(state, 'not-a-card'), state)
  assert.equal(chooseCard(state, undefined), state)
  assert.equal(chooseCard(null, 'soul'), null)
  assert.equal(chooseCard(undefined, 'soul'), undefined)
})

test('chooseCard 首轮没选时（无 picks）也不会替用户补选', () => {
  const fresh = start('first')
  assert.deepEqual(fresh.picks, [])
  const after = chooseCard(fresh, fresh.options[0])
  assert.equal(after.picks.length, 1)
  assert.equal(after.picks[0], fresh.options[0])
})

test('openShop / closeShop 只改 shopOpen，不篡改原场景与 picks、刷新、槽位', () => {
  const states = [start('first'), start('second'), start('dual'), start('shop'), start('error')]
  for (const base of states) {
    const view = { ...base, shopOpen: false }
    const before = snapshot(view)
    const opened = openShop(view)
    assert.equal(snapshot(view), before, 'openShop 不应修改入参')
    assert.equal(opened.shopOpen, true)
    assert.equal(opened.scene, view.scene, 'openShop 不应改场景')
    for (const key of ['picks', 'options', 'left', 'changed', 'later']) {
      assert.deepEqual(opened[key], view[key], `openShop 不应改 ${key}`)
    }
    const closed = closeShop(opened)
    assert.equal(closed.shopOpen, false)
    assert.equal(closed.scene, view.scene, '关店回原场景')
    assert.deepEqual(closed.picks, view.picks)
    assert.deepEqual(closed.options, view.options)
    assert.equal(closed.left, view.left)
    assert.deepEqual(closed.changed, view.changed)
    const { shopOpen: _a, ...closedRest } = closed
    const { shopOpen: _b, ...viewRest } = view
    assert.deepEqual(closedRest, viewRest)
  }
})

test('商店开关是幂等的：重复开/重复关不改变状态', () => {
  const state = { ...start('second'), shopOpen: false }
  const opened = openShop(state)
  assert.equal(openShop(opened), opened, '已开再开应原样返回')
  const closed = closeShop(opened)
  assert.equal(closeShop(closed), closed, '已关再关应原样返回')
})

test('刷新后的状态开商店：刷新结果（changed/left/options）在开关来回后不丢', () => {
  const second = start('second', ['soul'])
  const fresh = refresh(second, 0)
  assert.equal(fresh.left, second.left - 1)
  const view = { ...fresh, shopOpen: false }
  const round = closeShop(openShop(view))
  assert.deepEqual(round, view)
  assert.deepEqual(round.changed, fresh.changed)
  assert.equal(round.left, fresh.left)
})

test('任意场景都能开关商店，关店后场景和已选保持原样', () => {
  for (const key of Object.keys(scenes)) {
    const view = { ...start(key), shopOpen: false }
    const opened = openShop(view)
    assert.equal(opened.shopOpen, true)
    assert.equal(opened.scene, key)
    const closed = closeShop(opened)
    assert.equal(closed.shopOpen, false)
    assert.equal(closed.scene, key)
    assert.deepEqual(closed.picks, view.picks)
  }
})

test('未知状态：openShop/closeShop 原样返回不抛错', () => {
  for (const weird of [null, undefined, 0, '', 'x', []]) {
    assert.equal(openShop(weird), weird)
    assert.equal(closeShop(weird), weird)
  }
  const missing = {}
  assert.equal(openShop(missing).shopOpen, true)
  assert.equal(closeShop(missing), missing)
})

test('error 场景：不显示装备建议（advice 为空），无警告文案', () => {
  const err = start('error')
  assert.equal(err.scene, 'error')
  assert.equal(shopAdvice(openShop(err)), null)
  // 开商店不改变 error 场景
  const opened = openShop(err)
  assert.equal(opened.scene, 'error')
  assert.equal(opened.shopOpen, true)
})

test('nextItem：无已选直接推荐心之钢（芮尔贴身开团，普攻叠加永久生命）', () => {
  const zero = nextItem([])
  assert.equal(zero.length, 3)
  assert.deepEqual(zero, ['heart', '心之钢', '贴身开团，蓄力后普攻叠永久生命。'])
  assert.equal(JSON.stringify(zero), JSON.stringify(nextItem()), '同输入稳定（无参同 []）')
  // 不能出现「强化还没选满，先给保底」这类话
  assert.equal(/保底|还没选满|未选/.test(zero[2]), false)
})

test('nextItem：一张且非 soul 时按这一张直接给合适成装与理由', () => {
  const onePick = {
    fire: '日炎圣盾', cycle: '冰霜之心', heart: '狂徒铠甲', shield: '振奋盔甲',
    bolt: '千变者贾修', armor: '无终恨意', tear: '千变者贾修',
  }
  for (const [id, name] of Object.entries(onePick)) {
    const row = nextItem([id])
    assert.equal(row.length, 3, `${id} 应返回 3 段`)
    assert.equal(row[1], name, `${id} 的成装名`)
    assert.ok(row[2] && row[2].length > 4, `${id} 应有理由`)
    assert.equal(/保底|还没选满|未选|无法|未知|警告/.test(row[2]), false)
    assert.equal(row[2].includes('已选'), false)
  }
  const soul = nextItem(['soul'])
  assert.equal(soul[1], '千变者贾修')
  assert.deepEqual(soul, nextItem(['soul']))
})

test('nextItem：两张已选时与原行为一致，且不与 0/1 张混淆', () => {
  assert.equal(nextItem(['soul', 'shield'])[1], '振奋盔甲')
  assert.equal(nextItem(['soul', 'armor'])[1], '无终恨意')
  assert.equal(nextItem(['soul', 'bolt'])[1], '千变者贾修')
  assert.equal(nextItem(['soul', 'tear'])[1], '千变者贾修')
  assert.equal(nextItem(['fire', 'cycle'])[1], '无终恨意')
  // 不泄露预设已选：0/1 张结果不与 shop 预设（soul+armor）的答案相同
  assert.notDeepEqual(nextItem([]), nextItem(['soul', 'armor']))
  assert.notDeepEqual(nextItem(['soul']), nextItem(['soul', 'armor']))
  assert.equal(nextItem([])[2].includes('吞噬灵魂'), false)
})

test('chooseCard：已开店 / battle / error / shop 时拒绝推进', () => {
  const opened = openShop({ ...start('first'), shopOpen: false })
  assert.equal(opened.shopOpen, true)
  assert.equal(chooseCard(opened, opened.options[0]), opened, '已开店时不能选牌')

  const battle = start('battle', ['soul', 'shield'])
  assert.equal(chooseCard(battle, battle.options[0]), battle, 'battle 时拒绝')
  const battleNoFlag = { ...battle, shopOpen: false }
  assert.equal(chooseCard(battleNoFlag, battle.options[0]), battleNoFlag, 'battle 拒绝不依赖 shopOpen')

  const err = start('error')
  assert.equal(chooseCard(err, err.options[0]), err, 'error 时拒绝')

  const shop = start('shop')
  assert.equal(chooseCard(shop, shop.options[0]), shop, 'shop 预设时拒绝')

  const second = { ...start('second'), shopOpen: false }
  assert.notEqual(chooseCard(second, second.options[0]), second, 'second 仍可推进')
})

test('全流程：首轮→次轮→battle→openShop→closeShop 状态不丢', () => {
  const first = start('first')
  const a = chooseCard(first, first.options[0])
  const b = chooseCard(a, a.options[0])
  assert.equal(b.scene, 'battle')
  assert.deepEqual(b.picks, [first.options[0], a.options[0]])
  const opened = openShop(b)
  assert.equal(opened.shopOpen, true)
  assert.equal(opened.scene, 'battle')
  assert.deepEqual(opened.picks, b.picks)
  const closed = closeShop(opened)
  assert.equal(closed.scene, 'battle')
  assert.deepEqual(closed.picks, b.picks)
  assert.equal(closed.shopOpen, false)
})

test('每种已选组合仅开店时提供建议，无概率或保底话术', () => {
  const variants = [[], ...Object.keys(cards).flatMap(a => [[a], ...Object.keys(cards).filter(b => b !== a).map(b => [a, b])])]
  for (const picks of variants) {
    const state = start('battle', picks)
    assert.equal(shopAdvice(state), null)
    const opened = openShop(state)
    assert.deepEqual(shopAdvice(opened), nextItem(picks))
    assert.doesNotMatch(shopAdvice(opened)[2], /概率|命中率|不确定|权重|估计|保底|没选满|未知|无法|置信度/)
    assert.equal(shopAdvice(closeShop(opened)), null)
  }
})
