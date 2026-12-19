// 仅构建时拉取版本固定的简中元数据，不下载美术资源，不把词库写入源码。
import { readFileSync, existsSync, mkdirSync, writeFileSync } from "node:fs";
import { execFileSync } from "node:child_process";
const dir = ".cache/cd16/", version = "16.24";
mkdirSync(dir, {recursive:true});
function load(name) {
  const file = dir + name + ".json";
  if (!existsSync(file)) {
    const rel = name === "kiwi" ? "game/maps/modespecificdata/kiwi.bin" :
      name === "map12" ? "game/data/maps/shipping/map12/map12.bin" :
      name === "item-groups" ? "game/items.cdtb.bin" :
      name === "messages" ? "game/zh_cn/data/menu/en_us/lol.stringtable" :
      "plugins/rcp-be-lol-game-data/global/zh_cn/v1/" + name;
    const url = name === "resources"
      ? `https://ddragon.leagueoflegends.com/cdn/${version}.1/data/en_US/champion.json`
      : name === "map-items" ? `https://ddragon.leagueoflegends.com/cdn/${version}.1/data/zh_CN/item.json`
      : `https://raw.communitydragon.org/${version}/${rel}.json`;
    const data = execFileSync("curl.exe", ["-fsS", "--max-time", "90", "--retry", "2", url], { maxBuffer:64*1024*1024 });
    JSON.parse(data);
    writeFileSync(file, data);
  }
  return JSON.parse(readFileSync(file, "utf8"));
}
const table = load("messages").entries;
const keys = new Set(load("augment-lists").find(x=>x.modeName === "KIWI").augmentList.map(x=>x.split("/").pop()));
const tiers = { kGold:"金色", kSilver:"银色", kPrismatic:"棱彩" };
function text(key, name, desc) {
  // 同时校验名字、后缀技能槽和 KIWI 系列说明，不从单个中文形容词猜绑定。
  if (key.startsWith("GoH_PentakillAug_")) {
    const slot = key.split("_").pop(), n = "QWER".indexOf(slot)+1;
    const stem = `goh_pentakillaug_${n}_`;
    if (n && table[stem+"name"] === name && table[stem+"modifier_suffix"]?.includes(`SpellSlot.${slot}:DisplayName`) &&
        table.kiwi_goh_pentakillaug_generic_tooltip?.includes("技能急速")) return slot+"技能获得急速，并增强伤害、治疗和护盾效果";
    return "";
  }
  return desc.replace(/<br[^>]*>/gi," ").replace(/<[^>]+>|{{.*?}}|%i:[^%]+%/g,"").replace(/@[^@]*@%?/g,"…").trim();
}
// 以模式记录显式引用为准。共享文案可用，其他模式同名文案不能替代明确引用。
const kiwi = load("kiwi");
const definitions = new Map(Object.values(kiwi).filter(v=>v?.__type === "AugmentData").map(v=>[v.AugmentNameId,v]));
// 标签冲突只用于审查刷新目标。缺省的强化标签不等于入池许可。
function mask(value) {
  if (!Number.isSafeInteger(value) || value < 0 || value > 0x7fffffff) throw Error("强化标签值不符");
  return value;
}
// 两个条件只对应第二个强化。并读摘要和详细提示，不从总叠层或相邻公式推算。
function secondBonus(def, summary) {
  const health = def.AugmentNameId === "SoulEater";
  if (!health && def.AugmentNameId !== "ARAM_PhenomenalEvil") return 0;
  const marker = health ? "@StartingHPIfSecondAugmentTT@生命值" : "@StartingAPIfSecondAugment@法术强度";
  const tooltip = table[def.AugmentTooltipTra.toLowerCase()];
  if (![summary, tooltip].every(t => t?.includes("第二个强化符文") && t.includes(marker))) return 0;
  const spell = kiwi[def.RootSpell]?.mSpell;
  if (health) {
    // 16.24 的 StartingHPIfSecondAugmentTT 是命名计算项，只有一个固定常量。
    const calc = spell?.mSpellCalculations?.["{37029355}"];
    const parts = calc?.mFormulaParts;
    if (calc?.__type === "GameCalculation" && parts?.length === 1 &&
        parts[0].__type === "NumberCalculationPart" && parts[0].mNumber === 300) return 300;
  } else {
    const entries = spell?.DataValues?.filter(v => v.name === "StartingAPIfSecondAugment");
    const values = entries?.length === 1 && entries[0].values;
    if (values?.length === 7 && values.every(v => v === 40)) return 40;
  }
  return 0;
}
// 保持坚定的摘要只说明施法收益。非首项补偿须由详细说明与同一个技能的数据共同证明。
function laterResists(def) {
  if (def.AugmentNameId !== "TitansPulse") return 0;
  const tip = table[def.AugmentTooltipTra?.toLowerCase()]?.replace(/<[^>]+>/g, "");
  if (!tip?.includes("如果这不是你的第一个强化符文，获得@AdditionalARMR@护甲和魔抗")) return 0;
  const data = kiwi[def.RootSpell]?.mSpell?.DataValues;
  if (!Array.isArray(data)) return 0;
  const entries = data.filter(v => v?.name === "AdditionalARMR");
  const values = entries.length === 1 && entries[0].values;
  return Array.isArray(values) && values.length === 7 && values.every(v => v === 20) ? 20 : 0;
}
// 同一条模式定义中的摘要、详述和七档固定值相符时，才把数量交给排序与贴条。
const immediate = new Map([
  ["ARAM_Stats", 2], ["ARAM_StatsOnStats", 3], ["ARAM_StatsOnStatsOnStats", 4], ["Donation", 1750]
]);
function immediateAmount(def, summary) {
  const amount = immediate.get(def.AugmentNameId);
  if (!amount) return 0;
  const gold = def.AugmentNameId === "Donation";
  const field = gold ? "GoldAmount" : "AmountOfStatAnvils";
  const tip = table[def.AugmentTooltipTra.toLowerCase()];
  const entries = kiwi[def.RootSpell]?.mSpell?.DataValues?.filter(v => v.name === field);
  const values = entries?.length === 1 && entries[0].values;
  if (!Array.isArray(values) || values.length !== 7 || !values.every(v => v === amount) ||
      ![summary,tip].every(s => s?.includes(`@${field}@`) && s.includes(gold ? "金币" : "属性锻造器") &&
        s.includes("在你的下一次强化符文选取时，每个栏位获得一次额外的刷新") === (amount === 4)))
    throw Error("即时奖励与模式说明不符："+def.AugmentNameId);
  return amount;
}
const Augments = [];
const remaining = new Set(keys);
let disabled = 0;
for (const x of load("cherry-augments")) {
  const key = x.augmentNameId;
  if (!keys.has(key)) continue;
  if (!remaining.delete(key)) throw Error("重复模式强化："+key);
  const def = definitions.get(key), name = x.nameTRA.trim();
  if (!def || def.AugmentPlatformId !== x.id || table[def.NameTra.toLowerCase()]?.trim() !== name ||
      ["银色","金色","棱彩"][def.rarity ?? 0] !== tiers[x.rarity]) throw Error("模式强化定义冲突："+key);
  if (def.Enabled === false) { disabled++; continue; }
  if (!name) continue;
  const source = def.DescriptionTra.toLowerCase();
  const description = table[source];
  if (!description) throw Error("缺失模式说明："+key);
  const SmallIcon = (def.AugmentSmallIconPath || "").toLowerCase();
  const ImmediateAmount = immediateAmount(def, description);
  let desc = ImmediateAmount ? description.replace(key === "Donation" ? "@GoldAmount@" : "@AmountOfStatAnvils@", String(ImmediateAmount)) : description;
  if (key === "ARAM_TransmuteChaos") {
    // 混沌说明里的 @AugmentsToGrantToolTipOnly@ 只认 RootSpell 的 DataValues：七档全为2才填，
    // 其余情况按目录构建失败处理，不猜数量。
    const values = kiwi[def.RootSpell]?.mSpell?.DataValues ?? [];
    const counts = values.find(v => v.name === "AugmentsToGrantToolTipOnly")?.values;
    if (!description.includes("@AugmentsToGrantToolTipOnly@") || counts?.length !== 7 || !counts.every(v => v === 2))
      throw Error("混沌强化数量不符合定义：" + key);
    desc = desc.replace("@AugmentsToGrantToolTipOnly@", String(counts[0]));
  }
  if (key === "ARAM_TransmuteGold" || key === "ARAM_TransmutePrismatic") {
    if (!description.includes(key === "ARAM_TransmuteGold" ? "黄金阶强化符文" : "棱彩阶强化符文") || !description.includes("1个随机"))
      throw Error("质变品质说明不符：" + key);
  }
  Augments.push({Id:x.id, Key:key, Name:name, SmallIcon, ImmediateAmount, Tier:tiers[x.rarity], Text:text(key,name,desc),
    SecondBonus:secondBonus(def, description), LaterResists:laterResists(def),
    Tags:def.mAugmentTags === undefined ? 0 : mask(def.mAugmentTags)});
}
if (remaining.size) throw Error("缺失模式强化："+[...remaining].join("、"));
// 同一地图上的 ARAM、KIWI、KIWI_JADE 共享部分配置，只跟随 KIWI 自身的引用。
const map = load("map12");
const mode = map["Maps/Shipping/Map12/Modes/KIWI"];
if (mode?.mModeName !== "Kiwi" || !mode.itemLists?.length) throw Error("缺失 KIWI 物品表");
const restrictionKey = "Globals/ChampionAugmentTags";
const restrictions = map[restrictionKey];
if (!mode.Configs.includes(restrictionKey) || restrictions?.__type !== "ChampionAugmentTagList")
  throw Error("缺少 KIWI 英雄排除标签");
const excludedByHero = new Map();
for (const row of restrictions.ChampionTags) {
  const alias = row.championName.split("/").pop().toLowerCase();
  if (row.__type !== "ChampionAugmentTags" || !row.championName.startsWith("Characters/") ||
      !alias || excludedByHero.has(alias)) throw Error("英雄排除标签冲突：" + alias);
  excludedByHero.set(alias, mask(row.mExcludedTags));
}
// Riot 英文资源类型有固定枚举名称。仅匹配同版编号和别名，不按中文名猜英雄。
const resources = load("resources");
if (resources.version !== version+".1") throw Error("英雄资源信息版本不符");
const byId = new Map(Object.values(resources.data).map(h=>[Number(h.key),h]));
const Heroes = load("champion-summary").filter(x=>x.id>0 && x.id<1000 && x.roles.length).map(x=>{
  const hero = byId.get(x.id);
  if (!hero || hero.id.toLowerCase() !== x.alias.toLowerCase() || typeof hero.partype !== "string")
    throw Error("英雄资源信息不符："+x.alias);
  const ExcludedTags = excludedByHero.get(x.alias.toLowerCase());
  if (ExcludedTags === undefined) throw Error("缺少英雄标签："+x.alias);
  return { Alias:x.alias, Name:x.description, Title:x.name, Roles:x.roles, ExcludedTags, UsesMana:hero.partype === "Mana" };
});
// 传说按 KIWI 自己的商店分组核对。是否上架、能否直购与背包内的品质分别处理。
const shopGroups = map[mode.mItemShopData]?.AllItemGroupDefinitionsOverride?.groups;
const legendary = shopGroups?.filter(g=>g.groupName === "shop_group_legendary");
if (legendary?.length !== 1 || table.shop_group_legendary !== "传说" ||
    legendary[0].EpicnessesInGroup?.length !== 1 || legendary[0].EpicnessesInGroup[0] !== 5)
  throw Error("缺少 KIWI 传说装备的商店分组");
const legendaryRank = legendary[0].EpicnessesInGroup[0];
const records = load("item-groups");
const byGroup = new Map();
const conflicts = new Map();
for (const key of mode.itemLists) {
  const list = map[key];
  if (list?.__type !== "GameModeItemList") throw Error("无法解析模式物品表："+key);
  for (const ref of list.mItems) {
    const entry = records[ref];
    if (entry?.__type !== "ItemData" || ref !== "Items/"+entry.itemID) throw Error("物品引用不符："+ref);
    const id = entry.itemID;
    if (conflicts.has(id)) continue;
    conflicts.set(id, new Set());
    for (const group of entry.mItemGroups) {
      if (records[group]?.__type !== "ItemGroup") throw Error("缺失物品组："+group);
      if (records[group].mMaxGroupOwnable !== 1) continue;
      if (!byGroup.has(group)) byGroup.set(group, []);
      const peers = byGroup.get(group);
      for (const other of peers) {
        conflicts.get(id).add(other);
        conflicts.get(other).add(id);
      }
      peers.push(id);
    }
  }
}
// 地图和模式仅限定候选范围，不能证明本局一定上架。重复材料必须按数量核对。
const mapItems = load("map-items");
if (mapItems.version !== version+".1" || mapItems.type !== "item") throw Error("地图物品版本不符");
function mapRecipe(x) {
  const entry = mapItems.data[x.id];
  if (!conflicts.has(x.id) || !entry || entry.maps?.[12] !== true || entry.gold?.purchasable !== true ||
      entry.inStore === false || entry.hideFromAll || entry.requiredChampion || entry.requiredAlly ||
      !x.inStore || x.requiredChampion || x.requiredAlly || x.requiredBuffCurrencyName) return false;
  const parts = (entry.from ?? []).map(Number).sort((a,b)=>a-b);
  const actual = [...x.from].sort((a,b)=>a-b);
  return entry.name === x.name.trim() && x.priceTotal === entry.gold.total &&
    parts.length === actual.length && parts.every((id,i)=>id===actual[i]);
}
// 碎裂的护臂属于已用状态。中娅正向配方只列未使用编号，需反查两套升级去向。
const broken = mapItems.data[2421];
const Items = load("items").filter(x=>x.id>0 && x.name.trim()).map(x=>({
  Id:x.id, Name:x.name.trim(), From:x.from, KiwiRecipe:mapRecipe(x), Price:x.priceTotal,
  Conflicts:[...(conflicts.get(x.id) ?? [])],
  KiwiLegendary:conflicts.has(x.id) && records["Items/"+x.id].epicness === legendaryRank,
  UsedArmguard:x.id===2421 && conflicts.has(x.id) && broken?.maps?.[12]===true && broken.into?.includes("3157")===true &&
    x.to.includes(3157) && broken.name===x.name && broken.description.includes("仍然可以用于升级"),
  // 同名不同编号可能有不同属性。排除只回蓝、随机属性和没有明确法力值的条目。
  GrantsMana:x.categories.includes("Mana") && /[0-9]+法力(?!回复)/.test(
    (x.description.match(/<stats>(.*?)<\/stats>/s)?.[1] ?? "").replace(/<[^>]*>|\s/g,"")),
  Finished:!!(x.inStore && (!x.to.length || [2526,322526].includes(x.id)) && x.priceTotal>=1800 && !x.isEnchantment && !x.requiredChampion && !x.requiredAlly && !x.requiredBuffCurrencyName)
}));
if (!Heroes.length || !Items.length || !Augments.length || Augments.some(x=>!x.Tier) || new Set(Augments.map(x=>x.Name)).size!==Augments.length) throw Error("版本目录不完整或强化名冲突");
writeFileSync(dir+"catalog.json", JSON.stringify({Heroes, Items, Augments}));
console.log(`KIWI ${version}: heroes=${Heroes.length} records=${keys.size} disabled=${disabled} named=${Augments.length} descriptions=${Augments.filter(x=>x.Text).length} items=${Items.length} kiwiItems=${conflicts.size} recipes=${Items.filter(i=>i.KiwiRecipe).length}`);
