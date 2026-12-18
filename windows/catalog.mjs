// 仅构建时拉取版本固定的简中元数据，不下载美术资源，不把词库写入源码。
import { readFileSync, existsSync, mkdirSync, writeFileSync } from "node:fs";
import { execFileSync } from "node:child_process";
const dir = ".cache/cd16/", version = "16.24";
mkdirSync(dir, {recursive:true});
function load(name) {
  const file = dir + name + ".json";
  if (!existsSync(file)) {
    const rel = name === "messages" ? "game/zh_cn/data/menu/en_us/lol.stringtable" :
      "plugins/rcp-be-lol-game-data/global/zh_cn/v1/" + name;
    const data = execFileSync("curl.exe", ["-fsS", "--max-time", "90", "--retry", "2",
      `https://raw.communitydragon.org/${version}/${rel}.json`], { maxBuffer:64*1024*1024 });
    JSON.parse(data);
    writeFileSync(file, data);
  }
  return JSON.parse(readFileSync(file, "utf8"));
}
const table = load("messages").entries;
const keys = new Set(load("augment-lists").find(x=>x.modeName === "KIWI").augmentList.map(x=>x.split("/").pop()));
const tiers = { kGold:"金色", kSilver:"银色", kPrismatic:"棱彩" };
function text(key, name) {
  // 同时校验名字、后缀技能槽和 KIWI 系列说明，不从单个中文形容词猜绑定。
  if (key.startsWith("GoH_PentakillAug_")) {
    const slot = key.split("_").pop(), n = "QWER".indexOf(slot)+1;
    const stem = `goh_pentakillaug_${n}_`;
    if (n && table[stem+"name"] === name && table[stem+"modifier_suffix"]?.includes(`SpellSlot.${slot}:DisplayName`) &&
        table.kiwi_goh_pentakillaug_generic_tooltip?.includes("技能急速")) return slot+"技能获得急速，并增强伤害、治疗和护盾效果";
    return "";
  }
  const full = key.toLowerCase(), short = full.replace(/^aram_/, "");
  for (const code of new Set([full, short])) for (const stem of ["kiwi_augment_", "kiwi_"]) {
    const prefix = stem + code + "_";
    if (table[prefix+"name"] && table[prefix+"name"].trim() !== name) continue;
    const desc = table[prefix+"description"] || table[prefix+"summary"] || table[prefix+"tooltip"];
    if (desc) return desc.replace(/<br[^>]*>/gi," ").replace(/<[^>]+>|{{.*?}}/g,"").replace(/@[^@]*@%?/g,"…").trim();
  }
  return ""; // 不拿其他模式同名效果补空。
}
const Augments = load("cherry-augments").filter(x=>keys.has(x.augmentNameId) && x.nameTRA.trim()).map(x=>({
  Id:x.id, Key:x.augmentNameId, Name:x.nameTRA.trim(), Tier:tiers[x.rarity], Text:text(x.augmentNameId,x.nameTRA.trim())
}));
const Heroes = load("champion-summary").filter(x=>x.id>0 && x.id<1000 && x.roles.length).map(x=>({
  Alias:x.alias, Name:x.description, Title:x.name, Roles:x.roles
}));
const Items = load("items").filter(x=>x.id>0 && x.name.trim()).map(x=>({
  Id:x.id, Name:x.name.trim(), From:x.from,
  Finished:!!(x.inStore && (!x.to.length || [2526,322526].includes(x.id)) && x.priceTotal>=1800 && !x.isEnchantment && !x.requiredChampion && !x.requiredAlly && !x.requiredBuffCurrencyName)
}));
if (!Heroes.length || !Items.length || !Augments.length || Augments.some(x=>!x.Tier) || new Set(Augments.map(x=>x.Name)).size!==Augments.length) throw Error("版本目录不完整或强化名冲突");
writeFileSync(dir+"catalog.json", JSON.stringify({Heroes, Items, Augments}));
console.log(`KIWI ${version}: heroes=${Heroes.length} records=${keys.size} named=${Augments.length} descriptions=${Augments.filter(x=>x.Text).length} items=${Items.length}`);
