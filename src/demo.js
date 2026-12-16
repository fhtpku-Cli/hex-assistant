// 离线演示。名称与金色品质取自 CommunityDragon 16.24 KIWI，效果参考 LoL Wiki ARAM: Mayhem。
// 刷新顺序、次数和推荐仅用于演示，不推断实际出牌概率。
export const scenes = { first: "首轮", refresh: "刷新", second: "第二轮", dual: "双推荐", shop: "商店", error: "异常" }
export const cards = {
  soul: ["吞噬灵魂", "定身敌方英雄，永久叠生命", "Q 眩晕、W 击飞都能叠血"],
  fire: ["火上浇油", "普攻附加可叠加的灼烧", "芮尔攻速慢，灼烧难叠高"],
  cycle: ["循环往复", "获得技能急速", "更快打出第二套控制"],
  heart: ["星界躯体", "大幅加血，降低自身输出", "开团更耐打，但伤害打折"],
  shield: ["黎明使者的坚决", "跌至半血以下时持续回血", "心之钢撑血，半血时回得更多"],
  bolt: ["坦克引擎", "参与击杀叠生命，阵亡掉层", "放大心之钢的血量，怕先倒"],
  armor: ["不动如山", "获得余震和冰川增幅", "W 击飞加双抗，还能减速留人"],
  tear: ["面包和黄油", "提升 Q 技能急速", "更常用 Q 破盾、接晕"],
}

export function start(scene = "first", picks) {
  const shop = scene === "shop"
  const battle = scene === "battle"
  const later = shop || battle || scene === "second" || scene === "dual"
  const selected = picks ?? (shop ? ["soul", "armor"] : battle ? [] : later ? ["soul"] : [])
  const pool = scene === "dual" ? ["bolt", "armor", "shield", "tear"]
    : later ? ["shield", "armor", "tear", "cycle", "bolt"] : ["soul", "fire", "cycle"]
  const state = { scene, later, picks: selected,
    options: pool.filter(id => !selected.includes(id)).slice(0, 3),
    changed: [], left: later ? 1 : 2,
  }
  return scene === "refresh" ? refresh(state, 1) : state
}

export function refresh(state, index) {
  if (!state.left || !state.options[index] || state.changed.includes(index)) return state
  const pool = state.later ? ["bolt", "cycle", "heart", "tear"] : ["heart", "tear"]
  const next = pool.find(id => !state.options.includes(id) && !state.picks.includes(id))
  if (!next) return state
  return { ...state, scene: state.later ? state.scene : "refresh", left: state.left - 1,
    changed: [...state.changed, index], options: state.options.map((id, i) => index === i ? next : id) }
}

export function advice({ options, picks, left, changed }) {
  const first = picks[0]
  const order = first === "soul" ? ["tear", "armor", "bolt", "shield", "cycle"]
    : ["soul", "armor", "shield", "bolt", "cycle", "tear", "heart", "fire"]
  const best = order.find(id => options.includes(id))
  const dual = first === "soul" && best === "armor" && options.includes("bolt")
  const reasons = Object.fromEntries(options.map(id => [id, cards[id][2]]))
  if (first === "soul") {
    reasons.tear = "Q 冷却更短，晕人叠血更快"
    reasons.bolt = "心之钢和吞噬灵魂叠的血都能放大"
    reasons.armor = "已有两种叠血手段，补双抗扛集火"
  } else if (first) {
    reasons.armor = {
      cycle: "先靠余震扛住，等下一套控制",
      heart: "星界躯体已撑血，余震补双抗",
      fire: "冰川减速留人，方便追着普攻",
      tear: "Q 更常转好，方便抓人触发余震",
    }[first] ?? cards.armor[2]
  }
  const reroll = left > 0 && options.includes("fire") && !changed.includes(options.indexOf("fire"))
  let tip = `留${cards[best][0]}，省下刷新`
  if (!left) tip = "刷新机会已用完"
  else if (dual) tip = "两张都契合，保留刷新机会"
  else if (reroll) tip = `保留${cards[best][0]}，火上浇油可换${options.includes("heart") ? "技能急速" : "生存强化"}`
  else if (first === "soul") tip = "已有心之钢，缩短控制间隔更划算"
  else if (first) tip = "锁子甲只加护甲，留不动如山补双抗"
  return { tip, rows: options.map(id => ({ id, reason: reasons[id],
    label: dual ? ({ bolt: "上限", armor: "稳健" }[id] ?? "备选")
      : id === best ? "推荐" : id === "fire" && reroll ? "可刷新" : "备选",
  })) }
}

// 只有一张已选时：按这一张给出下一件合适成装（不引用任何未确认的已选）。
const onePickAdvice = {
  soul: ["armor", "千变者贾修", "吞噬灵魂叠出的生命，配双抗更能扛住集火。"],
  fire: ["fire", "日炎圣盾", "贴身持续灼烧，补足两次普攻之间的伤害。"],
  cycle: ["tear", "冰霜之心", "再补技能急速，同时降低附近敌人的攻速。"],
  heart: ["shield", "狂徒铠甲", "星界躯体提供额外生命，更容易触发脱战回血。"],
  shield: ["shield", "振奋盔甲", "补魔抗，放大黎明使者的回血和 W 护盾。"],
  bolt: ["armor", "千变者贾修", "补双抗，减少阵亡掉层的风险。"],
  armor: ["armor", "无终恨意", "余震扛第一波，贴身久战靠无终恨意回血。"],
  tear: ["armor", "千变者贾修", "补双抗扛住集火，争取再打一次 Q。"],
}

export function nextItem(picks = []) {
  const [first, second] = Array.isArray(picks) ? picks : []
  if (!second) {
    if (!first) return ["heart", "心之钢", "贴身开团，蓄力后普攻叠永久生命。"]
    if (onePickAdvice[first]) return [...onePickAdvice[first]]
    return ["heart", "心之钢", "贴身开团，蓄力后普攻叠永久生命。"]
  }
  if (second === "shield") return ["shield", "振奋盔甲", "补魔抗，放大黎明使者的回血和 W 护盾。"]
  if (second === "armor") return ["armor", "无终恨意", "余震扛第一波，贴身久战靠无终恨意回血。"]
  if (second === "bolt") return ["armor", "千变者贾修", "补双抗，减少阵亡掉层的风险。"]
  if (second === "tear" && first === "soul") return ["armor", "千变者贾修", "Q 眩晕叠生命，贾修补双抗。"]
  return ["armor", "无终恨意", `锁子甲合成，贴身回血，撑到下一轮${second === "tear" ? "Q" : "控制"}。`]
}
