import React, { useId } from "react"

const gems = {
  soul: ["#edffff", "#6cffe6", "#009faa", "#153260"],
  fire: ["#fffcd6", "#ffcc43", "#ff5022", "#950636"],
  cycle: ["#fff6ff", "#dfacff", "#9563f8", "#422382"],
  heart: ["#fff0e2", "#ff887f", "#f1254e", "#670930"],
  armor: ["#ffffed", "#bfecff", "#5c8ab2", "#212f52"],
  tear: ["#efffff", "#6fe9ff", "#2475ff", "#262177"],
  rell: ["#fffad9", "#ffd879", "#bd713f", "#4d2144"],
  shield: ["#efffec", "#aaff9c", "#24b481", "#103659"],
  bolt: ["#fffff1", "#fff886", "#ffb31e", "#ab4023"],
}

function Pair({ children }) {
  return <>{children}<g transform="translate(100) scale(-1 1)">{children}</g></>
}

export function Sigil({ name = "soul", size = 84, ...props }) {
  const uid = useId().replace(/:/g, "")
  const [white, light, mid, dark] = gems[name] ?? gems.soul
  const paint = key => `url(#${uid}-${key})`
  const gem = paint("gem"), metal = paint("metal"), core = paint("core")
  let shape
  switch (name) {
    case "fire":
      shape = <>
        <path fill={gem} stroke={light} d="M48 3C71 16 61 35 76 44Q81 39 80 26C109 68 76 93 52 96C18 95 1 68 21 37Q21 54 30 53C20 27 54 26 48 3Z"/>
        <path fill={dark} d="M12 58Q17 80 40 82C16 61 57 43 54 24Q71 41 66 59L79 52Q75 86 52 94Q18 93 12 58"/>
        <path fill={core} d="M53 94Q25 85 41 59L45 69Q55 61 53 40C78 65 78 86 53 94"/>
        <path fill={white} d="M53 93Q42 85 57 67L56 78L63 74Q64 85 53 93M29 26Q23 16 40 9Z"/>
      </>
      break
    case "cycle":
      shape = <>
        {[0, 120, 240].map(a => <g key={a} transform={`rotate(${a} 50 50)`}>
          <path fill={gem} stroke={light} d="M12 57C4 22 37 2 60 12L58 2L87 25L52 35L58 25Q29 18 12 57Z"/>
          <path fill={dark} d="M12 57Q23 13 69 20L52 35L58 25Q30 19 12 57"/>
          <path fill={white} d="M14 36Q23 9 61 13L58 2L69 20Q36 6 14 36"/>
        </g>)}
        <path fill={core} stroke={white} d="M50 33L64 50L50 67L36 50Z"/>
        <path fill={white} d="M50 37V51L39 50Z"/>
      </>
      break
    case "heart":
      shape = <>
        <path fill={gem} stroke={light} d="M50 94L7 48L11 23L32 14L50 26L68 14L89 23L93 48Z"/>
        <Pair>
          <path fill={dark} d="M7 48L28 57L50 94Z M32 14L26 32L50 40L50 26Z"/>
          <path fill={white} d="M32 14L16 39L11 23Z"/>
          <path fill={metal} stroke="#392837" d="M4 32L27 55L40 51L50 62V96L13 61L24 64L8 51Z"/>
          <path fill="#28304a" d="M22 57L41 63L50 86Z"/>
        </Pair>
        <path fill={core} d="M50 42L60 65L50 85L40 65Z"/>
        <path fill={white} d="M22 30L27 21L38 27Z"/>
      </>
      break
    case "tear":
      shape = <>
        <path fill={gem} stroke={light} d="M54 4C50 24 87 40 83 66C78 108 14 99 17 60C19 41 45 30 54 4Z"/>
        <path fill={dark} d="M54 4L47 37L27 63L38 82L63 79L82 57Q86 91 48 94C18 91 8 64 25 43Z"/>
        <path fill={core} d="M51 28L73 63L51 87L30 63Z"/>
        <path fill={white} d="M51 28L44 59L30 63Z M71 46L56 34L54 4Z"/>
        <path fill={metal} d="M6 52Q21 87 50 88Q78 87 94 52L86 76L50 98L14 76Z"/>
      </>
      break
    case "armor":
    case "rell":
    case "shield":
      shape = name === "rell" ? <>
        <path fill={gem} stroke={light} d="M50 4L79 23L85 73L50 96L15 73L21 23Z"/>
        <Pair>
          <path fill={metal} stroke="#35213e" d="M50 8L18 30L12 84L35 72L43 92L50 95Z"/>
          <path fill="#161830" d="M50 55L16 39L26 59L38 65L43 89L50 94Z"/>
          <path fill={gem} d="M5 7L50 46V64L13 35Z"/>
          <path fill={white} d="M5 7L15 31L50 46Z"/>
          <path fill={light} d="M26 51L42 56L43 61Z"/>
        </Pair>
        <path fill={gem} stroke={light} d="M50 2L62 25L50 81L38 25Z"/>
        <path fill={white} d="M50 3L50 40L39 25Z"/>
      </> : name === "armor" ? <>
        <Pair>
          <path fill={gem} stroke={light} d="M50 27L25 8L10 21L24 86L50 96Z"/>
          <path fill={metal} d="M33 16L10 13L2 46L26 39L28 52L50 66V39Z"/>
          <path fill={dark} d="M2 46L19 26L27 22L21 39ZM17 51L50 68V76L25 67L50 82V91L22 79Z"/>
          <path fill={light} d="M31 16L50 31V39Z"/>
        </Pair>
        <path fill={core} stroke={white} d="M50 32L62 46L50 62L38 46Z"/>
      </> : <>
        <path fill={metal} stroke={white} d="M50 5L92 18Q91 74 50 96Q9 74 8 18Z"/>
        <path fill={gem} stroke={dark} strokeWidth="4" d="M50 15L81 25Q81 60 50 84Q19 60 19 25Z"/>
        <path fill={dark} d="M50 15L81 25L50 38V84L27 55L50 38Z"/>
        <path fill={metal} d="M50 13L57 36L79 40L57 48L50 82L43 48L21 40L43 36Z"/>
        <path fill={core} d="M50 28L60 41L50 57L40 41Z"/>
      </>
      break
    case "bolt":
      shape = <>
        <path fill={gem} stroke={light} d="M47 6H87L58 39L86 35L22 96L39 55L11 60Z"/>
        <path fill={dark} d="M22 96L53 46L86 35Z M87 6L48 42L58 39Z"/>
        <path fill={white} d="M11 60L47 6H87L54 15L29 48L53 46L22 96L39 55Z M13 22L30 30L23 13ZM75 69L94 55L83 74Z"/>
      </>
      break
    default:
      shape = <>
        <path fill={gem} stroke={light} d="M50 96C24 77 0 73 12 32L25 50C16 14 53 25 55 4Q74 11 71 35L89 23C81 51 103 68 50 96Z"/>
        <path fill={dark} d="M50 96L18 58L35 67Q23 30 56 22L49 31Q73 30 72 56L85 44L77 72Z"/>
        <path fill={core} d="M51 83C44 63 31 75 32 50Q37 28 63 35Q80 45 63 65Z"/>
        <path fill="#092343" d="M35 46Q49 48 47 59Q35 58 35 46M66 43Q64 57 53 58Q53 49 66 43M47 69L51 61L54 67Z"/>
        <path fill={white} d="M27 43Q23 26 49 21Z M36 44Q43 29 59 36L47 38Z M57 89L81 57L75 74Z"/>
      </>
  }
  return (
    <svg aria-hidden="true" width={size} height={size} viewBox="0 0 100 100" {...props}>
      <defs>
        <linearGradient id={`${uid}-gem`} x2="35%" y2="100%">
          <stop stopColor={white}/><stop offset=".29" stopColor={light}/>
          <stop offset=".69" stopColor={mid}/><stop offset="1" stopColor={dark}/>
        </linearGradient>
        <linearGradient id={`${uid}-metal`} x2="40%" y2="100%">
          {["#fff9dc", "#8296ab", "#3b4565", "#fff5cd", "#baa47b", "#434562", "#192034", "#c2e5f8"].map((color,i) =>
            <stop key={i} offset={i/7} stopColor={color}/>)}
        </linearGradient>
        <radialGradient id={`${uid}-core`} cx="42%" cy="43%" r="60%">
          <stop stopColor="#fff"/><stop offset=".53" stopColor={light}/><stop offset="1" stopColor={mid}/>
        </radialGradient>
        <radialGradient id={`${uid}-halo`}>
          <stop stopColor={mid} stopOpacity=".65"/><stop offset="1" stopColor={mid} stopOpacity="0"/>
        </radialGradient>
      </defs>
      <circle cx="50" cy="50" r="50" fill={paint("halo")}/>
      <g strokeLinejoin="round">{shape}</g>
      <path fill={white} d="M80 7L81 14L87 15L81 16L80 23L79 16L73 15L79 14ZM14 69L15 73L19 74L15 75L14 79L13 75L9 74L13 73Z"/>
    </svg>
  )
}
