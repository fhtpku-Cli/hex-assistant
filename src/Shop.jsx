import React, { useState } from "react"
import { Store, X } from "lucide-react"
import { Sigil } from "../art/Sigil.jsx"
import { shopAdvice } from "./shop.js"
import "./shop.css"

const shelves = [
  ["团战", [
    ["心之钢", "heart", "靠近敌人蓄力，普攻命中后永久增加生命值。"],
    ["狂徒铠甲", "shield", "额外生命值达标后，脱离战斗可快速回血。", 65],
    ["日炎圣盾", "fire", "持续灼烧附近的敌人。"],
    ["冰霜之心", "tear", "降低附近敌人的攻击速度。"],
    ["钢铁烈阳之匣", "bolt", "主动为附近友军提供护盾。"],
  ]],
  ["抗性", [
    ["无终恨意", "armor", "战斗中周期性伤害附近英雄，并回复生命值。"],
    ["千变者贾修", "armor", "持续与英雄作战后，提升额外护甲和魔抗。", 70],
    ["振奋盔甲", "shield", "增强自身受到的治疗和护盾。"],
    ["荆棘之甲", "soul", "受到普攻时反伤，并对攻击者施加重伤。", 165],
    ["自然之力", "cycle", "持续承受魔法伤害时，叠加魔抗和移速。", -110],
  ]],
  ["基础", [
    ["红水晶", "tear", "增加生命值。", 140],
    ["锁子甲", "armor", "增加护甲。", -28],
    ["抗魔斗篷", "shield", "增加魔法抗性。", 145],
    ["仙女护符", "cycle", "加快法力回复。"],
    ["蓝水晶", "tear", "增加法力值上限。", 32],
  ]],
]

function ItemIcon({ item: [, icon, , hue = 0] }) {
  return <Sigil name={icon} style={{ filter: `hue-rotate(${hue}deg)` }} />
}

export function Shop({ state, onClose }) {
  const advice = shopAdvice(state)
  const suggested = advice && shelves.flatMap(([, items]) => items).find(([name]) => name === advice[1])
  const [selected, setSelected] = useState(suggested ?? shelves[2][1][0])

  return <section className="shop-view" aria-label="装备商店">
    <div className="shop-window">
      <div className="shop-bar">
        <Store size={21} aria-hidden="true" />
        <h2>装备商店</h2>
        <button type="button" aria-label="关闭商店" onClick={onClose}><X size={22}/></button>
      </div>
      <div className="shop-body">
        <div className="shop-stock">
          {shelves.map(([category, items]) => <div key={category}>
            <h3>{category}</h3>
            <div className="shop-items">
              {items.map(item => <button type="button" key={item[0]} title={item[0]}
                aria-label={item[0]} aria-pressed={selected === item} onClick={() => setSelected(item)}>
                <ItemIcon item={item}/>
              </button>)}
            </div>
          </div>)}
        </div>
        <div className="shop-detail">
          <div className="shop-dial"><ItemIcon item={selected}/></div>
          <div><h3>{selected[0]}</h3><p>{selected[2]}</p></div>
        </div>
      </div>
    </div>
    {advice && <div className="shop-strip">
      <ItemIcon item={suggested ?? [advice[1], advice[0]]}/>
      <div><small>下一件成装</small><strong>{advice[1]}</strong></div>
      <p>{advice[2]}</p>
    </div>}
  </section>
}
