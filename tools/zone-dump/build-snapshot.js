// Dev tool: turns the   raw zone dumps into the bundled snapshot server/Data/quest-zones.json.
  // Keeps every vanilla zone (mod quests may reuse vanilla ids). Each point carries its collider boxes for area drawing.
  // Mod zones the dump picked up are dropped: the server reads them from each mod's WTT CustomQuestZones files at runtime.
  // Locked doors: only Door and KeycardDoor (same set DynamicMaps shows; containers, trunks and switches are dropped),
  // plus the Icebreaker's keypad, explosive and frozen hatch doors (11 spec §3; type Keypad / Explosive / Hatch).
  // Exits (10 spec): positions come from the dump (plugin 0.0.4+). English names come from exits/tarkovdev-exits.json
  // (tools/maps/fetch-tarkovdev-exits.js), or from the SPT en locale for keys tarkov.dev does not have (SPT 5.0 renamed the
  // Customs and Interchange exits). A map without a dump (sandbox_high) uses the tarkov.dev positions.
  // Usage: node build-snapshot.js [dumpDir] [outFile] [collectedWith] [modsDir] [sptDatabaseDir]
  const fs = require('fs')
  const path = require('path')
  
  const root = path.resolve(__dirname, '../..')
  const dumpDir = process.argv[2] ?? path.join(__dirname, 'dumps')
  const outFile = process.argv[3] ?? path.join(root, 'server/Data/quest-zones.json')
  const collectedWith = process.argv[4] ?? 'EFT 1.3.5.1.48982'
  const modsDir = process.argv[5] ?? 'F:/SPT5.0/SPT_Runtime/user/mods'
  const dbDir = process.argv[6] ?? 'F:/SPT5.0/SPT_Runtime/SPT_Data/database'
  
  const round = (n) => Math.round(n * 100) / 100
  const DOOR_TYPES = new Set(['Door', 'KeycardDoor'])
  // Icebreaker doors that open without a key (11 spec §3); the dump plugin 0.0.6 picks them up by Id or by object name.
  // Fixed keypad code: SPT 5.0 globals.json PasscodeSettings, list Icebreaker_passcode_quest_01.
  // The door ids are the same in the 5.0 dump; which door takes which code or tool is still unchecked in game.
  const SZ1_CHARGE = '69a0174087a75d2cbd0842e8' // SZ-1 explosive charge
  const GAS_TORCH = '67ab3d4b83869afd170fdd3f' // BBQ-S43 gas torch
  const KEYLESS_DOORS = {
    door_Icebreaker_Indoor_01_00001: { type: 'Keypad' },
    door_Icebreaker_Indoor_01_00008: { type: 'Keypad' },
    door_Icebreaker_Indoor_01_00010: { type: 'Keypad' },
    door_Icebreaker_Indoor_01_00017: { type: 'Keypad' },
    door_Icebreaker_Indoor_01_00051: { type: 'Keypad', code: '312220' },
    door_Icebreaker_Indoor_01_00052: { type: 'Keypad', code: '312220' },
    door_Icebreaker_Indoor_01_00059: { type: 'Keypad', code: '312220' },
    door_Icebreaker_Indoor_01_00060: { type: 'Keypad', code: '312220' },
    door_Icebreaker_Indoor_02_00084: { type: 'Keypad' },
    door_Icebreaker_Outdoor_00000: { type: 'Explosive', key: SZ1_CHARGE },
  }
  const NAMED_DOORS = {
    INTERACTIVE_Icebreaker_exterior_hatchway_door_frozen: { type: 'Hatch', key: GAS_TORCH },
  }
  // Quest switches (dump plugin 0.0.7): these targets are completed by repairing a breaker panel, not by entering a zone,
  // so the panel position stands in for the zone.
  const SWITCH_ZONES = {
    switch_Icebreaker_Design_Stuff_00004: 'fix_element_one',
    switch_Icebreaker_Design_Stuff_00003: 'fix_element_02',
    switch_Icebreaker_Design_Stuff_00002: 'fix_element_03',
  }
  const exitsFile = path.join(__dirname, 'exits', 'tarkovdev-exits.json')
  const exitsByMap = fs.existsSync(exitsFile) ? JSON.parse(fs.readFileSync(exitsFile, 'utf8')).maps : {}
  // map -> exit key -> tarkov.dev English name, for dumped exits
  const tdNames = Object.fromEntries(Object.entries(exitsByMap).map(([m, e]) => [m, Object.fromEntries(e.exits.map((x) => [x.key, x.name]))]))
  
  // WTT zones (map|id -> positions). A dumped zone is a mod copy only if a WTT zone has the same map, id and position
  // (within 1 m) — a mod that reuses a vanilla id at another spot must not knock the vanilla zone out.
  const wtt = new Map()
  for (const mod of fs.existsSync(modsDir) ? fs.readdirSync(modsDir) : []) {
    const dir = path.join(modsDir, mod, 'db', 'CustomQuestZones')
    if (!fs.existsSync(dir)) continue
    for (const file of fs.readdirSync(dir).filter((f) => f.endsWith('.json'))) {
      try {
        for (const z of JSON.parse(fs.readFileSync(path.join(dir, file), 'utf8'))) {
          const key = `${String(z.ZoneLocation).toLowerCase()}|${String(z.ZoneId).trim()}`
          if (!wtt.has(key)) wtt.set(key, [])
          wtt.get(key).push({ x: Number(z.Position.X), z: Number(z.Position.Z) })
        }
      } catch {}
    }
  }
  // Ground Zero high and low share the same zones; only one of them needs dumping (the server pairs the two maps).
  const isModCopy = (map, id, pos) =>
    [map, map.replace(/_high$/, '')].some((m) => (wtt.get(`${m}|${id}`) ?? []).some((w) => Math.hypot(w.x - pos.X, w.z - pos.Z) < 1))
  let modCopies = 0
  
  // Zones and doors of every <map>.json directly in dir.
  function collect(dir) {
  const zones = {}
  const doors = {}
  const dumpedExits = {}
  for (const file of fs.readdirSync(dir).filter((f) => f.endsWith('.json')).sort()) {
    const dump = JSON.parse(fs.readFileSync(path.join(dir, file), 'utf8'))
    // The game reports some ids capitalized (Sandbox, RezervBase); the server's locations folder is lowercase.
    const map = dump.Location.toLowerCase()
    const byId = (zones[map] ??= {})
    for (const zone of dump.Zones) {
      const id = zone.Id?.trim()
      if (!id) continue
      if (isModCopy(map, id, zone.Position)) { modCopies++; continue }
      const point = { x: round(zone.Position.X), y: round(zone.Position.Y), z: round(zone.Position.Z) }
      const boxes = boxesOf(zone)
      if (boxes.length > 0) point.boxes = boxes
      const points = (byId[id] ??= [])
      if (!points.some((p) => p.x === point.x && p.y === point.y && p.z === point.z)) points.push(point)
    }
    for (const sw of dump.Switches ?? []) {
      const id = SWITCH_ZONES[sw.Name]
      if (!id) continue
      const point = { x: round(sw.Position.X), y: round(sw.Position.Y), z: round(sw.Position.Z) }
      const points = (byId[id] ??= [])
      if (!points.some((p) => p.x === point.x && p.y === point.y && p.z === point.z)) points.push(point)
    }
    const list = (doors[map] ??= [])
    const add = (key, type, pos, code) => {
      const d = { key, type, x: round(pos.X), y: round(pos.Y), z: round(pos.Z) }
      if (code) d.code = code
      if (!list.some((o) => o.key === d.key && o.x === d.x && o.y === d.y && o.z === d.z)) list.push(d)
    }
    for (const door of dump.Doors ?? []) {
      const keyless = KEYLESS_DOORS[door.Id]
      if (keyless) add(keyless.key ?? '', keyless.type, door.Position, keyless.code)
      else if (DOOR_TYPES.has(door.Type) && door.KeyId) add(door.KeyId, door.Type, door.Position)
    }
    for (const obj of dump.Named ?? []) {
      const named = NAMED_DOORS[obj.Name]
      if (named) add(named.key, named.type, obj.Position)
    }
    if (list.length === 0) delete doors[map]
    // No entry for a map without exits (Terminal): the server would warn about every exit its database copied from another map.
    if (dump.Exits?.length || dump.Transits?.length) dumpedExits[map] = exitsOfDump(dump)
  }
  return { zones, doors, dumpedExits }
  }
  
  // Live-removed exits have no tarkov.dev name and no SPT locale entry either.
  const EXIT_NAMES = { ' V-Ex_light': 'Road to Military Base V-Ex' }
  const enLocale = JSON.parse(fs.readFileSync(path.join(dbDir, 'locales/global/en.json'), 'utf8'))
  const unnamedExits = []

  // tarkov.dev positions are the trigger collider's centre, so the dump uses the same point (falls back to the transform).
  function exitsOfDump(dump) {
    const centre = (row) => {
      const b = row.Bounds
      const p = b ? { X: (b.Min.X + b.Max.X) / 2, Y: (b.Min.Y + b.Max.Y) / 2, Z: (b.Min.Z + b.Max.Z) / 2 } : row.Position
      return { x: round(p.X), y: round(p.Y), z: round(p.Z) }
    }
    const map = dump.Location.toLowerCase()
    const named = tdNames[map] ?? {}
    // One key can appear more than once: a pmc and a scav trigger side by side, or an unused leftover far away (Streets E1, E4
    // and E6 have one 86-147 m off). Take the one tarkov.dev has, then an active one, then the first.
    const pick = (rows) => {
      const td = (exitsByMap[map]?.exits ?? []).find((x) => x.key === rows[0].Name)
      if (!td) return rows.find((e) => e.Active) ?? rows[0]
      const off = (e) => { const c = centre(e); return Math.hypot(c.x - td.x, c.y - td.y, c.z - td.z) }
      return rows.reduce((best, e) => (off(e) < off(best) ? e : best))
    }
    const exits = []
    for (const e of dump.Exits) {
      if (!e.Name || exits.some((x) => x.key === e.Name)) continue
      const name = named[e.Name] ?? EXIT_NAMES[e.Name] ?? enLocale[e.Name]
      if (!name) unnamedExits.push(`${map}/${e.Name}`)
      exits.push({ key: e.Name, name: name ?? e.Name.trim(), ...centre(pick(dump.Exits.filter((x) => x.Name === e.Name))) })
    }
    const transits = (dump.Transits ?? []).filter((t) => t.Id >= 0).map((t) => ({ id: String(t.Id), ...centre(t) }))
    exits.sort((a, b) => a.key.localeCompare(b.key))
    transits.sort((a, b) => Number(a.id) - Number(b.id))
    return { exits, transits }
  }

  /**
   * Area boxes (08 spec). Dumps from plugin 0.0.2+ carry each collider: a BoxCollider gives the real box (centre, size,
   * yaw) — the old Bounds is only its axis-aligned envelope and over-states rotated zones. y0/y1 is the collider's height
   * range, used to pick the floors an area spans. Older dumps fall back to that envelope with r = 0.
   */
  function boxesOf(zone) {
    const colliders = (zone.Colliders ?? []).filter((c) => c.Type === 'BoxCollider' && c.Center && c.Size)
    if (colliders.length > 0) {
      return colliders.map((c) => ({
        cx: round(c.Center.X), cz: round(c.Center.Z), sx: round(c.Size.X), sz: round(c.Size.Z),
        r: round(((c.Yaw % 360) + 360) % 360), y0: round(c.Min.Y), y1: round(c.Max.Y),
      }))
    }
    const b = zone.Bounds
    if (!b) return []
    return [{
      cx: round((b.Min.X + b.Max.X) / 2), cz: round((b.Min.Z + b.Max.Z) / 2),
      sx: round(b.Max.X - b.Min.X), sz: round(b.Max.Z - b.Min.Z), r: 0, y0: round(b.Min.Y), y1: round(b.Max.Y),
    }]
  }
  
  // Stable key order so regenerating produces a readable diff.
function render({ zones, doors, exits }) {
  const lines = [`  "zones": {`]
  const maps = Object.keys(zones).sort()
  maps.forEach((map, i) => {
    lines.push(`    ${JSON.stringify(map)}: {`)
    const ids = Object.keys(zones[map]).sort()
    ids.forEach((id, j) => {
      const comma = j < ids.length - 1 ? ',' : ''
      lines.push(`      ${JSON.stringify(id)}: ${JSON.stringify(zones[map][id])}${comma}`)
    })
    lines.push(`    }${i < maps.length - 1 ? ',' : ''}`)
  })
  lines.push(`  },`, `  "doors": {`)
  const doorMaps = Object.keys(doors).sort()
  doorMaps.forEach((map, i) => {
    // Sorted by key, then position, so regenerating produces a stable diff.
    const list = doors[map].sort((a, b) => a.key.localeCompare(b.key) || a.x - b.x || a.z - b.z)
    lines.push(`    ${JSON.stringify(map)}: [`)
    list.forEach((d, j) => lines.push(`      ${JSON.stringify(d)}${j < list.length - 1 ? ',' : ''}`))
    lines.push(`    ]${i < doorMaps.length - 1 ? ',' : ''}`)
  })
  lines.push(`  },`, `  "exits": {`)
  const exitMaps = Object.keys(exits).sort()
  exitMaps.forEach((map, i) => {
    lines.push(`    ${JSON.stringify(map)}: {`)
    for (const part of ['exits', 'transits']) {
      const list = exits[map][part]
      lines.push(`      ${JSON.stringify(part)}: [`)
      list.forEach((e, j) => lines.push(`        ${JSON.stringify(e)}${j < list.length - 1 ? ',' : ''}`))
      lines.push(`      ]${part === 'exits' ? ',' : ''}`)
    }
    lines.push(`    }${i < exitMaps.length - 1 ? ',' : ''}`)
  })
  lines.push(`  }`)
  return lines
}

const summary = ({ zones, doors, exits }) => {
  const maps = Object.keys(zones)
  const total = maps.reduce((n, m) => n + Object.keys(zones[m]).length, 0)
  const doorTotal = Object.values(doors).reduce((n, list) => n + list.length, 0)
  const exitTotal = Object.values(exits).reduce((n, e) => n + e.exits.length, 0)
  const transitTotal = Object.values(exits).reduce((n, e) => n + e.transits.length, 0)
  return `${maps.length} maps, ${total} zone ids, ${doorTotal} locked doors, ${exitTotal} exits, ${transitTotal} transits`
}

const dumped = collect(dumpDir)
const snapshot = { zones: dumped.zones, doors: dumped.doors, exits: { ...exitsByMap, ...dumped.dumpedExits } }
const lines = ['{', `  "collectedWith": ${JSON.stringify(collectedWith)},`, ...render(snapshot), '}', '']

fs.mkdirSync(path.dirname(outFile), { recursive: true })
fs.writeFileSync(outFile, lines.join('\n'))
console.log(`wrote ${outFile} (${modCopies} mod zone copies dropped)`)
console.log(summary(snapshot))
if (unnamedExits.length > 0) console.log(`exits without an English name: ${unnamedExits.join(', ')}`)
