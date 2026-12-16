import React, { useEffect, useState } from "react"
import { createRoot } from "react-dom/client"
import { RefreshCw, RotateCcw, Gem, ShoppingBag, MonitorPlay, ChevronsUp, Shield, Sparkles } from "lucide-react"
import { cva } from "class-variance-authority"
import { twMerge } from "tailwind-merge"
import scene from "../art/bridge.svg"
import { Sigil } from "../art/Sigil.jsx"
import { scenes, cards, start, advice, refresh } from "./demo"
import { Shop } from "./Shop.jsx"
import { openShop, closeShop, chooseCard } from "./shop.js"
import "./style.css"

const button = cva("inline-flex min-h-11 min-w-11 cursor-pointer items-center justify-center gap-2 transition-colors disabled:cursor-default", {
  variants: { variant: { control: "rounded-lg px-3 hover:bg-white/10 aria-pressed:bg-cyan-100/15 aria-pressed:text-cyan-100", pick: "pick", reroll: "reroll" } },
  defaultVariants: { variant: "control" },
})
function Button({ variant, className, ...props }) {
  return <button type="button" className={twMerge(button({ variant }), className)} {...props} />
}

function Loadout({ state }) {
  return <header className="loadout flex items-center justify-between gap-3">
    <div className="champion flex items-center gap-3">
      <div className="portrait"><Sigil name="rell" size={54}/></div>
      <div><strong>芮尔</strong><span className="level">{state.later ? 9 : 3} 级</span>
        <div className="inventory flex items-center gap-1"><Sigil name={state.later ? "armor" : "heart"} size={22}/>{state.later ? "心之钢 · 锁子甲" : "红水晶"}</div>
      </div>
    </div>
    {state.picks.length > 0 && <div className="history"><small>已选强化</small>{state.picks.map(id => <span key={id}><Sigil name={id} size={21}/>{cards[id][0]}</span>)}</div>}
  </header>
}

const symbols = { 推荐: Gem, 上限: ChevronsUp, 稳健: Shield, 可刷新: RefreshCw, 备选: Sparkles }
function Hint({ row }) {
  const Icon = symbols[row.label] ?? Gem
  return <div className="hint" data-label={row.label}>
    <b><Icon size={17}/>{row.label}</b>
    <p>{row.reason}</p>
  </div>
}

function Choices({ state, setState }) {
  const { rows, tip } = advice(state)
  const choose = id => setState(current => chooseCard(current, id))
  return <section className="choices">
    <div className="deck">
      {rows.map((row, i) => {
        const [title, effect] = cards[row.id]
        const active = ["推荐", "上限", "稳健"].includes(row.label)
        const used = state.changed.includes(i)
        return <article key={row.id} className={active ? "active" : ""}>
          <div className="metal"><div className="face">
            <Button variant="pick" aria-label={`选择${title}`} onClick={() => choose(row.id)}>
              <span className="medallion"><Sigil name={row.id} size={108}/></span>
              <span className="copy"><strong>{title}</strong><span>{effect}</span></span>
            </Button>
            <Button variant="reroll" disabled={!state.left || used} aria-label={`刷新${title}`} onClick={() => setState(current => refresh(current, i))}>
              <RefreshCw size={16}/>{used ? "已刷新" : "刷新"}
            </Button>
          </div></div>
          <Hint row={row}/>
        </article>
      })}
    </div>
    <div className="summary"><span><RefreshCw size={15}/>剩余 {state.left} 次</span>{tip}</div>
  </section>
}

const demoScenes = { first: scenes.first, refresh: scenes.refresh, second: scenes.second, dual: scenes.dual, battle: "对局" }

function initialState() {
  const requested = new URLSearchParams(location.search).get("scene")
  if (requested === "battle") return { ...start(), scene: "battle", shopOpen: false }
  const state = start(Object.hasOwn(scenes, requested) ? requested : "first")
  return state.scene === "shop" ? openShop(state) : { ...state, shopOpen: false }
}

function toggleShop(state) {
  return state.shopOpen ? closeShop(state) : openShop(state)
}

function App() {
  const [state, setState] = useState(initialState)
  const battle = state.scene === "battle" || state.scene === "shop"
  const picking = !battle && state.scene !== "error" && !state.shopOpen

  useEffect(() => {
    function handleKey(event) {
      if (event.repeat || event.isComposing || event.defaultPrevented || event.ctrlKey || event.altKey || event.metaKey || event.shiftKey) return
      if (event.target.isContentEditable || event.target.closest?.("input, textarea, select")) return
      if (event.key.toLowerCase() === "p") setState(toggleShop)
      else if (event.key === "Escape") setState(closeShop)
    }
    window.addEventListener("keydown", handleKey)
    return () => window.removeEventListener("keydown", handleKey)
  }, [])

  function showScene(key) {
    setState(current => key === "battle"
      ? { ...current, scene: "battle", shopOpen: false }
      : { ...start(key), shopOpen: false })
  }

  return <div className="world" style={{ "--scene": `url("${scene}")` }}>
    <Loadout state={state}/>
    <main aria-live="polite">
      {state.shopOpen && <Shop state={state} onClose={() => setState(closeShop)}/>}
      {picking && <>
        <div className="heading">
          <div>{state.later ? "第二轮" : "第一轮"} · 金色</div>
          <h1>选择强化符文</h1>
        </div>
        <Choices state={state} setState={setState}/>
      </>}
    </main>
    <footer className="demo">
      {picking && <p>点击卡牌选择强化，{state.later ? "返回对局" : "快进到第二轮"}</p>}
      {battle && !state.shopOpen && <p>对局中 · 打开商店查看出装建议</p>}
      <nav aria-label="原型演示">
        <b className="flex items-center gap-2"><MonitorPlay size={18}/>原型演示</b>
        <div className="scenes flex">
          {Object.entries(demoScenes).map(([key, name]) => <Button key={key} aria-pressed={key === "battle" ? battle : state.scene === key}
            onClick={() => showScene(key)}>{name}</Button>)}
        </div>
        <Button className="shop-toggle" aria-label={state.shopOpen ? "关闭商店（演示栏）" : "打开商店"}
          aria-expanded={state.shopOpen} aria-keyshortcuts="P" onClick={() => setState(toggleShop)}>
          <ShoppingBag size={17}/>{state.shopOpen ? "关闭商店" : "打开商店"}<kbd aria-hidden="true">P</kbd>
        </Button>
        <Button aria-label="重置" title="重置" onClick={() => showScene("first")}><RotateCcw size={17}/></Button>
      </nav>
    </footer>
  </div>
}
createRoot(document.getElementById("root")).render(<App/>)
