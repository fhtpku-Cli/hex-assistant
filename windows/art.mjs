import { build } from 'esbuild'
import { Resvg } from '@resvg/resvg-js'
import { readFileSync, writeFileSync, mkdirSync } from 'node:fs'
import { pathToFileURL } from 'node:url'
import React from 'react'
import { renderToStaticMarkup } from 'react-dom/server'

// 只转换仓库中的原创静态资源，不读取桌面或游戏画面。
const dest = '.cache/windows-art'
mkdirSync(dest, {recursive: true})
const entry = dest + '/icons.mjs'
await build({entryPoints:['art/Sigil.jsx'], outfile:entry, format:'esm', platform:'node', bundle:true, external:['react']})
const {Sigil} = await import(pathToFileURL(entry))
function raster(name, svg) {
  const data = new Resvg(svg, {font:{loadSystemFonts:false}}).render()
  writeFileSync(`${dest}/${name}.png`, data.asPng())
}
raster('bridge', readFileSync('art/bridge.svg','utf8').replaceAll('<use href=', '<use xlink:href=').replace('<svg ', '<svg xmlns:xlink="http://www.w3.org/1999/xlink" '))
for(const name of ['soul','fire','cycle','heart','armor','shield','bolt','tear','rell']) {
  raster(name, renderToStaticMarkup(React.createElement(Sigil,{name,size:256,xmlns:'http://www.w3.org/2000/svg'})))
}
