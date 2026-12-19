# Hex Assistant

腾讯国服 WeGame 海克斯大乱斗构筑助手的独立设计与离线验证项目。**当前不是可在游戏内运行的插件。**

目标是零额外操作：在每轮看懂当前候选和此前选择，考虑已有装备与刷新机会，只显示最有价值的一条建议。两条优质路线取舍明显时才并列。

- [首版产品假设](HYPOTHESIS.md)
- [阶段任务及验收](docs/PLAN.md)
- [国服功能与公开协议核对](docs/国服功能与协议.md)

## Windows 识别和决策开发分支

新增独立的双区域识别与推荐链路，验证读取本机接口响应、候选与已选证据、逐槽刷新比较和商店建议。自绘样本用来测试错误处理，不能证明真实国服界面具有同样的可见字段。未连接游戏，未提供实局安装包。详见[开发与验证记录](windows/联调记录.md)。

## Windows 离线联调版 0.2.4.0

独立 Windows 程序自动回放芮尔的 11 幕自绘场景。桌面回放和双区域验证共用跨轮记录、选牌和出装逻辑。回放的八张金卡和共享刷新次数仅用于演示，无法据此推断国服实局卡池。

[运行与构建](windows/使用说明.md) · [当前验证记录](windows/联调记录.md) · [模块说明](windows/README.md)

## Web 原型快速评审

安装 Node.js 24 和 pnpm 11 后，在仓库根目录执行：

```sh
pnpm install --frozen-lockfile --ignore-scripts
pnpm build
pnpm test
```

双击 `dist/index.html` 即可离线体验。页面不读取游戏，也不需要登录。按钮只用于模拟游戏事件。点一次「火上浇油」下的刷新，再依次选「吞噬灵魂」和「面包和黄油」。重置后换选「循环往复」，比较同样的第二轮为何得到不同建议。二轮选完即回到对局，出装建议不会自己弹出。点「打开商店」或按 P 模拟开店，关店用 ×、P 或 Esc。按键只控制原型，正式方案依据商店是否可见，不要求额外按键。

### 强化候选 · 卡下贴条

![首轮卡下贴条](docs/design-ref/inline.png)

### 商店打开 · 仅附一条成装建议

![装备商店旁的贴条](docs/design-ref/shop.png)

[阶段验证报告](docs/VALIDATION.md) · [验收用例](docs/CASES.md) · [机制参考](https://wiki.leagueoflegends.com/en-us/ARAM%3A_Mayhem/Augments) · [16.24 模式清单](https://raw.communitydragon.org/16.24/plugins/rcp-be-lol-game-data/global/zh_cn/v1/augment-lists.json)

界面用固定的原创模拟场景、有限分支和演示次数，不能推断实际可选池、刷新限制与出装强度。推荐原因和动线是评审对象。

## 数据及使用边界

只提交原创演示和合成验证材料。不包含玩家数据、游戏画面、可执行的游戏接入、自动操作或逆向工程。不得把演示效果当作已获平台批准的产品或真实概率。

本项目独立开发，未获 Riot Games、腾讯或 WeGame 背书。

Hex Assistant is not endorsed by Riot Games and does not reflect the views or opinions of Riot Games or anyone officially involved in producing or managing Riot Games properties. Riot Games and all associated properties are trademarks or registered trademarks of Riot Games, Inc.
