import React, { useState } from "react"
import { createRoot } from "react-dom/client"
import { RefreshCw, RotateCcw, Gem, PanelRight, PanelsTopLeft, MonitorPlay, CircleDashed, ChevronsUp, Shield, Sparkles } from "lucide-react"
import { cva } from "class-variance-authority"
import { twMerge } from "tailwind-merge"
import scene from "../art/bridge.svg"
import { Sigil } from "../art/Sigil.jsx"
import { scenes, cards, start, advice, refresh, nextItem } from "./demo"
import "./style.css"

const button = cva("inline-flex min-h-11 min-w-11 cursor-pointer items-center justify-center gap-2 transition-colors disabled:cursor-default", {
  variants: { variant: { control: "rounded-lg px-3 hover:bg-white/10 aria-pressed:bg-cyan-100/15 aria-pressed:text-cyan-100", pick: "pick", reroll: "reroll" } },
  defaultVariants: { variant: "control" },
})
function Button({ variant, className, ...props }) {
  return <button type="button" className={twMerge(button({ variant }), className)} {...props} />
}

function Loadout({ state }) {
  return <header className="flex items-center justify-between gap-3">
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
function Hint({ row, side }) {
  const Icon = symbols[row.label] ?? Gem
  return <div className="hint" data-label={row.label}>
    <b><Icon size={17}/>{row.label}</b>
    {side && <strong>{cards[row.id][0]}</strong>}
    <p>{row.reason}</p>
  </div>
}

function Choices({ state, setState, side }) {
  const { rows, tip } = advice(state)
  const choose = id => setState(start(state.later ? "shop" : "second", [...state.picks, id]))
  return <section className={side ? "choices side" : "choices"}>
    <div className="deck">
      {rows.map((row, i) => {
        const [title, effect] = cards[row.id]
        const active = !side && ["推荐", "上限", "稳健"].includes(row.label)
        const used = state.changed.includes(i)
        return <article key={row.id} className={active ? "active" : ""}>
          <div className="metal"><div className="face">
            <Button variant="pick" aria-label={`选择${title}`} onClick={() => choose(row.id)}>
              <span className="medallion"><Sigil name={row.id} size={108}/></span>
              <span className="copy"><strong>{title}</strong><span>{effect}</span></span>
            </Button>
            <Button variant="reroll" disabled={!state.left || used} aria-label={`刷新${title}`} onClick={() => setState(refresh(state, i))}>
              <RefreshCw size={16}/>{used ? "已刷新" : "刷新"}
            </Button>
          </div></div>
          {!side && <Hint row={row}/>}
        </article>
      })}
    </div>
    {side && <aside><h2><Gem size={17}/>强化建议</h2>{rows.map(row => <Hint key={row.id} row={row} side/>)}</aside>}
    <div className="summary"><span><RefreshCw size={15}/>剩余 {state.left} 次</span>{tip}</div>
  </section>
}

function Shop({ picks }) {
  const [icon, name, reason] = nextItem(picks)
  return <section className="notice"><Sigil name={icon} size={94}/><div><small>下一件成装</small><h2>{name}</h2><p>{reason}</p></div></section>
}

const query = new URLSearchParams(location.search)
function App() {
  const [side, setSide] = useState(query.get("mode") === "B")
  const [state, setState] = useState(() => start(Object.hasOwn(scenes, query.get("scene")) ? query.get("scene") : "first"))
  const error = state.scene === "error"
  const shop = state.scene === "shop"
  return <div className="world" style={{ "--scene": `url("${scene}")` }}>
    <Loadout state={state}/>
    <main aria-live="polite">
      <div className="heading"><div>{shop ? "装备商店" : error ? "强化助手" : state.later ? "第二轮 · 金色" : "第一轮 · 金色"}</div>
        <h1>{shop ? "出装建议" : error ? "等待识别" : "选择强化符文"}</h1>
      </div>
      {error ? <section className="notice"><CircleDashed size={42}/><div><h2>未能确认已选强化</h2><p>确认后自动恢复建议。</p></div></section>
        : shop ? <Shop picks={state.picks}/> : <Choices state={state} setState={setState} side={side}/>}
    </main>
    <footer>
      <p>{shop || error ? "模拟对局 · 切换场景继续预览" : "点击卡牌模拟选择 · 查看下一轮搭配"}</p>
      <nav aria-label="原型演示">
        <b className="flex items-center gap-2"><MonitorPlay size={18}/>原型演示</b>
        <div className="modes flex">
          <Button aria-pressed={!side} onClick={() => setSide(false)}><PanelsTopLeft size={16}/>A 贴条</Button>
          <Button aria-pressed={side} onClick={() => setSide(true)}><PanelRight size={16}/>B 侧栏</Button>
        </div>
        <div className="scenes flex">{Object.entries(scenes).map(([key, name]) => <Button key={key} aria-pressed={state.scene === key} onClick={() => setState(start(key))}>{name}</Button>)}</div>
        <Button aria-label="重置" title="重置" onClick={() => {setSide(false); setState(start())}}><RotateCcw size={17}/></Button>
      </nav>
    </footer>
  </div>
}
createRoot(document.getElementById("root")).render(<App/>)
