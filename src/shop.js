// 商店开关与选牌推进（纯数据层）：不修改传入状态对象，只返回新状态。
// 状态形状：start(...) 的状态对象再带 shopOpen:boolean。
import { start, nextItem } from "./demo.js"

const isState = state => !!state && typeof state === "object" && !Array.isArray(state)
const BLOCKED = new Set(["battle", "shop", "error"])

// 只改 shopOpen：不篡改 scene，picks / options / left / changed 原样保留。
// 未知或非对象状态按原样返回，不抛错。
export function openShop(state) {
  if (!isState(state) || state.shopOpen === true) return state
  return { ...state, shopOpen: true }
}

// 只改 shopOpen：关闭商店回到原场景（scene 从未被改过），已选、刷新、槽位不受影响。
export function closeShop(state) {
  if (!isState(state) || state.shopOpen !== true) return state
  return { ...state, shopOpen: false }
}

// 只有商店可见、已选记录可信时才返回一条推荐。
export function shopAdvice(state) {
  if (state?.shopOpen !== true || state.scene === "error" || !Array.isArray(state.picks)) return null
  return nextItem(state.picks)
}

// 选一张候选推进：首轮进 second（原型快进），次轮选完进 battle 对局，绝不直接显示成装提示。
// 只接受当前候选里的 id；不替用户补选，不越权改候选，不清空刷新机会。
// 已开店、已在对局/商店/异常态时拒绝推进，原样返回。
export function chooseCard(state, id) {
  if (!isState(state) || state.shopOpen === true || BLOCKED.has(state.scene)) return state
  if (!Array.isArray(state.options) || !state.options.includes(id)) return state
  const picks = [...state.picks, id]
  const next = state.later ? start("battle", picks) : start("second", picks)
  return { ...next, shopOpen: false }
}
