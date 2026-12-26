import type { LockedDoor, Objective, Requirement, Reward } from '../api/catalog'
import type { T, UiKey } from '../i18n/index'
import type { NameLookup } from './derive'
import type { StepRef } from './steps'

// UI 에 의존하지 않는 표시 문자열 계산 (스펙 §4.1, §4.2). JSX 를 만들지 않고
// "조각(parts)" 을 돌려줘서 LineList 가 questId 가 있는 조각만 링크로 그린다.
// 문구는 전부 t('fmt.*') — i18n/<lang>.json 에서 온다. t 를 인자로 받으므로 React 없이 테스트된다.

export type Tone = 'normal' | 'muted' | 'warn'

export interface TextPart {
  text: string
  /** 있으면 이 조각은 해당 퀘스트로 점프하는 링크 */
  questId?: string
}

export interface FormattedLine {
  parts: TextPart[]
  tone: Tone
  /** 줄 아래 접어 두는 목록(추가 보상과 같은 모양) */
  sub?: { label: string; lines: FormattedLine[] }
}

const plain = (text: string, tone: Tone = 'normal'): FormattedLine => ({ parts: [{ text }], tone })

/** 테스트·툴팁용: 조각을 이어붙인 전체 문장 */
export function lineText(line: FormattedLine): string {
  return line.parts.map((p) => p.text).join('')
}

export function formatInt(n: number): string {
  return n.toLocaleString('en-US')
}

export function formatSigned(n: number): string {
  return n > 0 ? `+${n}` : `${n}`
}

/** 초 → H:MM (시는 자리수 제한 없음) */
export function formatDuration(sec: number): string {
  const h = Math.floor(sec / 3600)
  const m = Math.floor((sec % 3600) / 60)
  return `${h}:${String(m).padStart(2, '0')}`
}

export function shortId(id: string): string {
  return id.slice(0, 8)
}

/** 시작 조건이 받는 퀘스트 상태의 문구. 진행 순서로 적어 데이터 순서와 상관없이 같은 문장이 되게 한다. */
const NEED_STATUS_KEYS: [string, UiKey][] = [
  ['AvailableForStart', 'fmt.questAvailable'],
  ['Started', 'fmt.questStarted'],
  ['AvailableForFinish', 'fmt.questReady'],
  ['Success', 'fmt.questDone'],
  ['Fail', 'fmt.questFailed'],
]

/** needStatuses 를 빠짐없이 나열한다(§4.1 quest 행). 모르는 상태(모드·신규 SPT)는 원문 그대로 맨 뒤에. */
function statusLabel(needStatuses: string[], t: T): string {
  const known = NEED_STATUS_KEYS.filter(([status]) => needStatuses.includes(status)).map(([, key]) => t(key))
  const unknown = needStatuses.filter((s) => !NEED_STATUS_KEYS.some(([status]) => status === s))
  return [...known, ...unknown].join(t('fmt.questStatusOr'))
}

const ENDINGS = new Set(['EscapedFromTarkovForHumanity', 'EscapedFromTarkovToFallInTheDarkness', 'YouDidntEscapeFromYourself', 'EscapedFromTarkovAndSurvived'])

/** "엔딩 루트: 인류를 위하여". 게임 로케일의 엔딩 이름이 비어 있어 i18n 에 둔다 */
export function endingLabel(ending: string, t: T): string {
  return t('tag.endingRoute', { name: ENDINGS.has(ending) ? t(`ending.${ending}` as UiKey) : ending })
}

/** "여정 4단계" */
export function stepName(s: StepRef, t: T): string {
  return t('fmt.chapterStep', { chapter: s.chapterName, n: s.number })
}

/** 카탈로그에 없는 퀘스트 자리에 쓸 말 */
export function missingQuestName(id: string, lookup: NameLookup, t: T): string {
  return lookup.isHidden?.(id) ? t('fmt.hiddenQuest') : t('fmt.unknownQuest', { id: shortId(id) })
}

export function formatRequirement(r: Requirement, lookup: NameLookup, t: T): FormattedLine {
  switch (r.kind) {
    case 'level':
      return plain(t('fmt.level', { compare: r.compare, value: r.value }))
    case 'prestige':
      return plain(t('fmt.prestige', { value: r.compare === '==' ? r.value : `${r.compare} ${r.value}` }))
    case 'quest': {
      const step = lookup.step?.(r.questId)
      if (!step && !r.resolved) return plain(missingQuestName(r.questId, lookup, t), lookup.isHidden?.(r.questId) ? 'muted' : 'warn')
      const parts: TextPart[] = [
        step ? { text: stepName(step, t), questId: step.chapterId } : { text: lookup.questName(r.questId) ?? r.questId, questId: r.questId },
        { text: ` ${statusLabel(r.needStatuses, t)}` },
      ]
      if (r.availableAfterSec >= 60) parts.push({ text: t('fmt.questWait', { duration: formatDuration(r.availableAfterSec) }) })
      return { parts, tone: 'normal' }
    }
    case 'traderLoyalty':
      return plain(t('fmt.loyalty', { trader: lookup.traderName(r.traderId), compare: r.compare, value: r.value }))
    case 'traderStanding':
      return plain(t('fmt.standing', { trader: lookup.traderName(r.traderId), compare: r.compare, value: r.value }))
    case 'questGroup': {
      const name = (id: string) => lookup.questName(id) ?? id
      const lines = r.quests
        .map((slot) => [...slot].sort((a, b) => name(a).localeCompare(name(b))))
        .sort((a, b) => name(a[0]).localeCompare(name(b[0])))
        .map((slot): FormattedLine => ({
          parts: slot.flatMap((id, i) => [...(i > 0 ? [{ text: t('fmt.questStatusOr') }] : []), { text: name(id), questId: id }]),
          tone: 'normal',
        }))
      return {
        ...plain(t('fmt.questGroup', { trader: lookup.traderName(r.traderId), tier: r.tier, n: r.value })),
        sub: lines.length > 0 ? { label: t('fmt.questGroupList', { n: lines.length }), lines } : undefined,
      }
    }
    case 'traderTalk':
      return plain(t('fmt.traderTalk', { trader: lookup.traderName(r.traderId) }))
    case 'other':
      return r.text !== '' ? plain(r.text) : plain(otherConditionText(r.conditionType, r.targetName, t), 'muted')
  }
}

/** 문구를 따로 둔 시작 조건 타입. 여기 없는 타입은 objectiveFallback("타입: 아이템") 으로 */
const OTHER_CONDITION_KEYS: Partial<Record<string, UiKey>> = {
  FindItem: 'fmt.findItemToStart',   // Icebreaker "Boreas": 전단지를 주우면 시작
}

/**
 * 해석하지 않는 시작 조건에 로케일이 없을 때의 문구. 목표의 대체 문구(formatObjective)와 같은 규칙 —
 * 서버가 대상 아이템 이름만 주고 문장 조립은 여기서 한다. 잠김 사유 요약(progress/format)도 이걸 쓴다.
 */
export function otherConditionText(conditionType: string, targetName: string | null, t: T): string {
  if (conditionType === 'GlobalVariableValue') return t('fmt.unknownStart')   // 무엇이 켜는지 모르는 변수
  if (targetName === null) return conditionType
  const key = OTHER_CONDITION_KEYS[conditionType]
  return key ? t(key, { name: targetName }) : t('fmt.objectiveFallback', { type: conditionType, name: targetName })
}

export function formatReward(r: Reward, lookup: NameLookup, t: T): FormattedLine {
  switch (r.kind) {
    case 'item':
      return plain(t('fmt.item', { name: r.name, count: formatInt(r.count) }))
    case 'assortUnlock':
      return plain(t('fmt.assortUnlock', { trader: lookup.traderName(r.traderId), name: r.name ?? t('fmt.unknownItem'), level: r.loyaltyLevel }))
    case 'production':
      return plain(t('fmt.production', { name: r.name ?? t('fmt.unknownProduction') }))
    case 'traderUnlock':
      return plain(t('fmt.traderUnlock', { trader: lookup.traderName(r.traderId) }))
    case 'traderStanding':
      return plain(t('fmt.standingReward', { trader: lookup.traderName(r.traderId), value: formatSigned(r.value) }))
    case 'experience':
      return plain(t('fmt.experience', { value: formatInt(r.value) }))
    case 'skill':
      return plain(t('fmt.skill', { skill: r.skill, value: r.value }))
    case 'achievement':
      return plain(t('fmt.achievement', { name: r.name ?? r.achievementId }))
    case 'other':
      return otherReward(r.rewardType, r.name ?? null, t)
  }
}

const NAMED_REWARDS: Partial<Record<string, UiKey>> = { CustomizationDirect: 'fmt.customization', TraderDialogueUnlock: 'fmt.dialogueUnlock' }
const PLAIN_REWARDS: Partial<Record<string, UiKey>> = { Pockets: 'fmt.pockets', WebPromoCode: 'fmt.promoCode' }

function otherReward(type: string, name: string | null, t: T): FormattedLine {
  const named = NAMED_REWARDS[type]
  if (named && name !== null) return plain(t(named, { name }))
  const key = PLAIN_REWARDS[type]
  return key ? plain(t(key)) : plain(type, 'muted')
}

export function formatObjective(o: Objective, t: T): FormattedLine {
  // text 가 비면 서버가 조건 로케일을 못 찾은 것. 모드가 조건만 추가하고 번역을 빼먹으면 여기로 온다.
  // 이때는 conditionType 에 대상 아이템 이름을 붙여 대체 문구를 만든다.
  let text = o.text
  if (text === '') {
    text = o.targetName === null
      ? o.conditionType
      : t('fmt.objectiveFallback', { type: o.conditionType, name: o.targetName })
  }
  if (o.targetCount !== null) text += t('fmt.objectiveCount', { n: formatInt(o.targetCount) })
  return plain(text)
}

/** 잠긴 문 말풍선(06·11 스펙): 열쇠는 이름만, 키카드·폭파문·해치는 종류 + 필요한 아이템, 키패드는 고정 코드가 있으면 코드. */
export function doorLabel(door: LockedDoor, t: T): string {
  switch (door.kind) {
    case 'keycard': return `${t('map.keycard')} · ${door.keyName}`
    case 'keypad': return door.code ? `${t('map.keypad')} · ${t('map.keypadCode', { code: door.code })}` : t('map.keypad')
    case 'explosive': return t('map.explosiveDoor', { item: door.keyName })
    case 'hatch': return t('map.frozenHatch', { item: door.keyName })
    default: return door.keyName
  }
}
