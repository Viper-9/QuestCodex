import { describe, expect, it } from 'vitest'
import { getT } from '../i18n/index'
import type { NameLookup } from './derive'
import type { LockedDoor } from '../api/catalog'
import { doorLabel, endingLabel, formatDuration, formatInt, formatObjective, formatRequirement, formatReward, formatSigned, lineText, shortId } from './format'

const ko = getT('kr')
const en = getT('en')
const lookup: NameLookup = {
  traderName: (id) => ({ prapor: 'Prapor', skier: 'Skier' } as Record<string, string>)[id] ?? id,
  questName: (id) => ({ debut: 'Debut', checking: 'Checking' } as Record<string, string>)[id],
}

describe('formatRequirement (§4.1)', () => {
  it('level: 레벨 {compare} {value}', () => {
    expect(lineText(formatRequirement({ kind: 'level', value: 2, compare: '>=' }, lookup, ko))).toBe('레벨 >= 2')
    expect(lineText(formatRequirement({ kind: 'level', value: 2, compare: '>=' }, lookup, en))).toBe('Level >= 2')
  })
  it('quest Success 포함 → 이름 링크 + 완료', () => {
    const l = formatRequirement({ kind: 'quest', questId: 'debut', needStatuses: ['Success'], availableAfterSec: 0, resolved: true }, lookup, ko)
    expect(l.parts).toEqual([{ text: 'Debut', questId: 'debut' }, { text: ' 완료' }])
    expect(l.tone).toBe('normal')
  })
  it('quest Started 만 → 시작', () => {
    expect(lineText(formatRequirement({ kind: 'quest', questId: 'debut', needStatuses: ['Started'], availableAfterSec: 0, resolved: true }, lookup, ko))).toBe('Debut 시작')
  })
  const statusLine = (needStatuses: string[], t = ko) =>
    lineText(formatRequirement({ kind: 'quest', questId: 'debut', needStatuses, availableAfterSec: 0, resolved: true }, lookup, t))
  it('quest 완료·실패 둘 다 받으면 둘 다 표시한다', () => {
    expect(statusLine(['Success', 'Fail'])).toBe('Debut 완료 또는 실패')
    expect(statusLine(['Success', 'Fail'], en)).toBe('Debut completed or failed')
  })
  it('quest 여러 상태는 데이터 순서와 상관없이 진행 순서로 표시한다', () => {
    expect(statusLine(['Success', 'Started'])).toBe('Debut 시작 또는 완료')
    expect(statusLine(['Fail', 'Success', 'AvailableForFinish', 'Started', 'AvailableForStart'])).toBe('Debut 수락 가능 또는 시작 또는 완료 보고 대기 또는 완료 또는 실패')
  })
  it('quest 실패만 요구하면 실패로 표시한다', () => {
    expect(statusLine(['Fail'])).toBe('Debut 실패')
  })
  it('quest 모르는 상태는 원문 그대로 맨 뒤에 붙인다', () => {
    expect(statusLine(['Weird', 'Success'])).toBe('Debut 완료 또는 Weird')
  })
  it('quest availableAfterSec > 0 → (완료 후 H:MM 대기)', () => {
    expect(lineText(formatRequirement({ kind: 'quest', questId: 'debut', needStatuses: ['Success'], availableAfterSec: 5400, resolved: true }, lookup, ko))).toBe('Debut 완료 (완료 후 1:30 대기)')
  })
  it('quest 1분 미만의 대기는 적지 않는다', () => {
    expect(lineText(formatRequirement({ kind: 'quest', questId: 'debut', needStatuses: ['Started'], availableAfterSec: 15, resolved: true }, lookup, ko))).toBe('Debut 시작')
  })
  it('quest 게임이 숨긴 퀘스트는 ID 대신 그렇다고 적는다', () => {
    const l = formatRequirement({ kind: 'quest', questId: 'h', needStatuses: ['Success'], availableAfterSec: 0, resolved: false }, { ...lookup, isHidden: (id) => id === 'h' }, ko)
    expect(l).toEqual({ parts: [{ text: '게임에 표시되지 않는 퀘스트' }], tone: 'muted' })
  })
  it('quest resolved:false → 알 수 없는 퀘스트 (id 앞 8자), warn, 링크 없음', () => {
    const l = formatRequirement({ kind: 'quest', questId: '5f2a91c0abcdef0123456789', needStatuses: ['Success'], availableAfterSec: 0, resolved: false }, lookup, ko)
    expect(lineText(l)).toBe('알 수 없는 퀘스트 (5f2a91c0)')
    expect(l.tone).toBe('warn')
    expect(l.parts[0].questId).toBeUndefined()
  })
  it('스토리 챕터의 단계를 요구하면 챕터 이름과 번호, 챕터로 링크', () => {
    const withStep: NameLookup = { ...lookup, step: (id) => (id === 's4' ? { chapterId: 'tour', chapterName: '여정', number: 4 } : undefined) }
    const l = formatRequirement({ kind: 'quest', questId: 's4', needStatuses: ['Success'], availableAfterSec: 0, resolved: false }, withStep, ko)
    expect(l.parts).toEqual([{ text: '여정 4단계', questId: 'tour' }, { text: ' 완료' }])
    expect(l.tone).toBe('normal')
  })
  it('quest resolved 인데 이름 조회 실패면 id 를 라벨로', () => {
    expect(lineText(formatRequirement({ kind: 'quest', questId: 'ghost', needStatuses: ['Success'], availableAfterSec: 0, resolved: true }, lookup, ko))).toBe('ghost 완료')
  })
  it('questGroup: 한 줄 문구 + 접어 둘 퀘스트 목록(이름순, 변수를 같이 쓰는 퀘스트는 "또는" 한 줄)', () => {
    const l = formatRequirement({ kind: 'questGroup', traderId: 'prapor', tier: 3, value: 2, compare: '>=', quests: [['debut'], ['ghost', 'checking']] }, lookup, ko)
    expect(lineText(l)).toBe('Prapor LL3 퀘스트 2개 이상 완료')
    expect(l.sub?.label).toBe('해당 퀘스트 (2)')
    expect(l.sub?.lines.map((x) => x.parts)).toEqual([
      [{ text: 'Checking', questId: 'checking' }, { text: ' 또는 ' }, { text: 'ghost', questId: 'ghost' }],
      [{ text: 'Debut', questId: 'debut' }],
    ])
  })
  it('traderTalk / 켜는 곳을 모르는 변수', () => {
    expect(lineText(formatRequirement({ kind: 'traderTalk', traderId: 'skier' }, lookup, ko))).toBe('Skier에게 말 걸기')
    const unknown = formatRequirement({ kind: 'other', conditionType: 'GlobalVariableValue', text: '', targetName: null }, lookup, ko)
    expect(lineText(unknown)).toBe('시작 방법 알 수 없음')
    expect(unknown.tone).toBe('muted')
  })
  it('traderLoyalty / traderStanding', () => {
    expect(lineText(formatRequirement({ kind: 'traderLoyalty', traderId: 'prapor', value: 2, compare: '>=' }, lookup, ko))).toBe('Prapor 충성도 >= 2')
    expect(lineText(formatRequirement({ kind: 'traderStanding', traderId: 'skier', value: 0.5, compare: '>' }, lookup, ko))).toBe('Skier 평판 > 0.5')
  })
  it('prestige: 딱 그 단계면 숫자만, 아니면 비교 기호와 함께', () => {
    expect(lineText(formatRequirement({ kind: 'prestige', value: 1, compare: '==' }, lookup, ko))).toBe('프레스티지 1')
    expect(lineText(formatRequirement({ kind: 'prestige', value: 2, compare: '>=' }, lookup, ko))).toBe('프레스티지 >= 2')
  })
  it('other: text 있으면 text, 없으면 conditionType 회색', () => {
    expect(formatRequirement({ kind: 'other', conditionType: 'Skill', text: '근력 10', targetName: null }, lookup, ko)).toEqual({ parts: [{ text: '근력 10' }], tone: 'normal' })
    expect(formatRequirement({ kind: 'other', conditionType: 'Skill', text: '', targetName: null }, lookup, ko)).toEqual({ parts: [{ text: 'Skill' }], tone: 'muted' })
    // 로케일 없는 FindItem 시작 조건(Icebreaker "Boreas") → 전용 문구, 모르는 타입은 "타입: 아이템"
    expect(formatRequirement({ kind: 'other', conditionType: 'FindItem', text: '', targetName: 'Paradigm Shipping poster' }, lookup, ko))
      .toEqual({ parts: [{ text: 'Paradigm Shipping poster 획득 시 시작' }], tone: 'muted' })
    expect(formatRequirement({ kind: 'other', conditionType: 'Weird', text: '', targetName: '전단지' }, lookup, ko))
      .toEqual({ parts: [{ text: 'Weird: 전단지' }], tone: 'muted' })
  })
})

describe('formatReward (§4.2)', () => {
  it('item: {name} ×{count}', () => {
    expect(lineText(formatReward({ kind: 'item', tpl: 't', name: '루블', iconUrl: null, count: 15000, categories: [] }, lookup, ko))).toBe('루블 ×15,000')
  })
  it('assortUnlock', () => {
    expect(lineText(formatReward({ kind: 'assortUnlock', traderId: 'prapor', tpl: 't', name: 'PM 9x18', iconUrl: null, loyaltyLevel: 1, categories: [] }, lookup, ko))).toBe('Prapor 판매 해금: PM 9x18 (LL1)')
    expect(lineText(formatReward({ kind: 'assortUnlock', traderId: 'prapor', tpl: null, name: null, iconUrl: null, loyaltyLevel: 2, categories: [] }, lookup, ko))).toBe('Prapor 판매 해금: 알 수 없는 아이템 (LL2)')
  })
  it('production', () => {
    expect(lineText(formatReward({ kind: 'production', areaType: 10, tpl: 't', name: 'Salewa', iconUrl: null }, lookup, ko))).toBe('제작 해금: Salewa')
    expect(lineText(formatReward({ kind: 'production', areaType: 10, tpl: null, name: null, iconUrl: null }, lookup, ko))).toBe('제작 해금: 알 수 없는 제작')
  })
  it('traderUnlock / traderStanding / experience / skill / achievement', () => {
    expect(lineText(formatReward({ kind: 'traderUnlock', traderId: 'skier' }, lookup, ko))).toBe('Skier 해금')
    expect(lineText(formatReward({ kind: 'traderStanding', traderId: 'prapor', value: 0.02 }, lookup, ko))).toBe('Prapor 평판 +0.02')
    expect(lineText(formatReward({ kind: 'traderStanding', traderId: 'prapor', value: -0.05 }, lookup, ko))).toBe('Prapor 평판 -0.05')
    expect(lineText(formatReward({ kind: 'experience', value: 1800 }, lookup, ko))).toBe('경험치 1,800')
    expect(lineText(formatReward({ kind: 'experience', value: 1800 }, lookup, en))).toBe('Experience 1,800')
    expect(lineText(formatReward({ kind: 'skill', skill: 'Endurance', value: 100 }, lookup, ko))).toBe('Endurance +100')
    expect(lineText(formatReward({ kind: 'achievement', achievementId: '6512…' }, lookup, ko))).toBe('업적: 6512…')
    expect(lineText(formatReward({ kind: 'achievement', achievementId: '6512…', name: '길잡이' }, lookup, ko))).toBe('업적: 길잡이')
  })
  it('other: 아는 보상은 이름으로', () => {
    expect(formatReward({ kind: 'other', rewardType: 'CustomizationDirect', name: 'Red paint' }, lookup, ko)).toEqual({ parts: [{ text: '은신처 꾸미기: Red paint' }], tone: 'normal' })
    expect(lineText(formatReward({ kind: 'other', rewardType: 'TraderDialogueUnlock', name: '예거' }, lookup, ko))).toBe('대화 해금: 예거')
    expect(lineText(formatReward({ kind: 'other', rewardType: 'Pockets', name: null }, lookup, ko))).toBe('주머니 확장')
    expect(lineText(formatReward({ kind: 'other', rewardType: 'WebPromoCode', name: null }, lookup, ko))).toBe('프로모션 코드')
    // 이름을 모르면 빈 칸을 남기지 않는다
    expect(lineText(formatReward({ kind: 'other', rewardType: 'CustomizationDirect', name: null }, lookup, ko))).toBe('CustomizationDirect')
  })
  it('other: rewardType 회색', () => {
    expect(formatReward({ kind: 'other', rewardType: 'StashRows' }, lookup, ko)).toEqual({ parts: [{ text: 'StashRows' }], tone: 'muted' })
  })
})

describe('formatObjective', () => {
  it('text + ×N', () => {
    expect(lineText(formatObjective({ conditionId: 'c', conditionType: 'HandoverItem', text: '창고 열쇠 인도', targetName: null, targetCount: 1, prep: null }, ko))).toBe('창고 열쇠 인도 ×1')
    expect(lineText(formatObjective({ conditionId: 'c', conditionType: 'Visit', text: '창고 위치 확인', targetName: null, targetCount: null, prep: null }, ko))).toBe('창고 위치 확인')
  })
  it('text 비고 targetName 있으면 conditionType + 아이템명, 톤은 일반', () => {
    expect(formatObjective({ conditionId: 'c', conditionType: 'HandoverItem', text: '', targetName: '황금 아령', targetCount: 1, prep: null }, ko))
      .toEqual({ parts: [{ text: 'HandoverItem: 황금 아령 ×1' }], tone: 'normal' })
  })
  it('text 비고 targetName 도 없으면 conditionType 만', () => {
    expect(formatObjective({ conditionId: 'c', conditionType: 'CounterCreator', text: '', targetName: null, targetCount: null, prep: null }, ko)).toEqual({ parts: [{ text: 'CounterCreator' }], tone: 'normal' })
  })
})

describe('endingLabel', () => {
  it('엔딩 이름은 번역, 모르는 엔딩은 원문', () => {
    expect(endingLabel('EscapedFromTarkovForHumanity', ko)).toBe('엔딩 루트: 인류를 위하여')
    expect(endingLabel('NewEnding', ko)).toBe('엔딩 루트: NewEnding')
  })
})

describe('helpers', () => {
  it('formatInt 천 단위 콤마, 소수는 그대로', () => {
    expect(formatInt(1800)).toBe('1,800')
    expect(formatInt(15000)).toBe('15,000')
    expect(formatInt(7)).toBe('7')
    expect(formatInt(1.5)).toBe('1.5')
  })
  it('formatSigned', () => {
    expect(formatSigned(0.02)).toBe('+0.02')
    expect(formatSigned(-0.05)).toBe('-0.05')
    expect(formatSigned(0)).toBe('0')
  })
  it('formatDuration H:MM', () => {
    expect(formatDuration(5400)).toBe('1:30')
    expect(formatDuration(60)).toBe('0:01')
    expect(formatDuration(90000)).toBe('25:00')
  })
  it('shortId 앞 8자', () => {
    expect(shortId('5f2a91c0abcdef0123456789')).toBe('5f2a91c0')
    expect(shortId('abc')).toBe('abc')
  })
})

describe('doorLabel (06·11 스펙)', () => {
  const door = (kind: LockedDoor['kind'], keyName = '', code?: string): LockedDoor =>
    ({ keyTpl: 'tpl', keyName, kind, position: { x: 0, y: 0, z: 0 }, code })
  it('열쇠·키카드는 열쇠 이름', () => {
    expect(doorLabel(door('door', 'Dorm room 314 key'), en)).toBe('Dorm room 314 key')
    expect(doorLabel(door('keycard', 'Red keycard'), ko)).toBe('키카드 · Red keycard')
  })
  it('키패드는 고정 코드가 있으면 코드까지', () => {
    expect(doorLabel(door('keypad'), ko)).toBe('키패드 잠금')
    expect(doorLabel(door('keypad', '', '312220'), en)).toBe('Keypad lock · code 312220')
  })
  it('폭파문·해치는 필요한 아이템', () => {
    expect(doorLabel(door('explosive', 'SZ-1 explosive charge'), en)).toBe('Blow open with: SZ-1 explosive charge')
    expect(doorLabel(door('hatch', 'BBQ-S44 gas torch'), en)).toBe('Melt the ice with: BBQ-S44 gas torch')
  })
})
