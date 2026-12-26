import { describe, expect, it } from 'vitest'
import { getT } from '../i18n/index'
import type { NameLookup } from '../wiki/derive'
import type { CatalogQuest } from '../api/catalog'
import type { QuestProgress } from '../api/progress'
import { lockReasonText, lockSummary, requirementLines, statusLabel } from './format'
import { objectiveLines } from './parts'

const ko = getT('kr')
const en = getT('en')
const lookup: NameLookup = { traderName: (id) => (id === 'pk' ? 'Peacekeeper' : id), questName: (id) => (id === 'q1' ? 'Mentor' : undefined) }

describe('statusLabel', () => {
  it('알려진 상태는 번역, 모르는 상태는 원문', () => {
    expect(statusLabel('AvailableForFinish', ko)).toBe('완료 보고 대기')
    expect(statusLabel('Started', en)).toBe('Active')
    expect(statusLabel('Weird', en)).toBe('Weird')
  })
})

describe('lockReasonText', () => {
  it('종류별 문구, 평판·충성도만 현재 값을 함께', () => {
    expect(lockReasonText({ kind: 'quest', questId: 'q1', needStatuses: ['Success'], currentStatus: 'Started' }, lookup, en))
      .toBe('Mentor: Completed needed')
    expect(lockReasonText({ kind: 'level', need: 61, compare: '>=', current: 47 }, lookup, ko)).toBe('레벨 61 필요')
    expect(lockReasonText({ kind: 'traderStanding', traderId: 'pk', need: 0.4, compare: '>=', current: 0.123 }, lookup, en))
      .toBe('Peacekeeper standing 0.40 needed (now 0.12)')
    expect(lockReasonText({ kind: 'faction', need: 'bear' }, lookup, en)).toBe('BEAR only')
  })
  it('상인 등급 퀘스트 개수·상인과 대화·모르는 변수', () => {
    expect(lockReasonText({ kind: 'questGroup', traderId: 'pk', tier: 3, need: 3, compare: '>=', current: 1 }, lookup, ko))
      .toBe('Peacekeeper LL3 퀘스트 3개 완료 필요 (지금 1)')
    expect(lockReasonText({ kind: 'traderTalk', traderId: 'pk' }, lookup, ko)).toBe('Peacekeeper에게 말 걸기 필요')
    expect(lockReasonText({ kind: 'other', conditionType: 'GlobalVariableValue', text: '', targetName: null }, lookup, ko)).toBe('시작 방법 알 수 없음')
  })
  it('잠긴 상인·프레스티지', () => {
    expect(lockReasonText({ kind: 'traderLocked', traderId: 'pk' }, lookup, ko)).toBe('Peacekeeper 해금 필요')
    expect(lockReasonText({ kind: 'traderLocked', traderId: 'pk' }, lookup, en)).toBe('Unlock Peacekeeper first')
    expect(lockReasonText({ kind: 'prestige', need: 1, compare: '==', current: 0 }, lookup, ko)).toBe('프레스티지 1 필요 (지금 0)')
  })
  it('카탈로그에 없는 선행(숨긴 내부 퀘스트 등)은 알 수 없는 퀘스트로', () => {
    expect(lockReasonText({ kind: 'quest', questId: '69bbfae89ce356593c0e2f35', needStatuses: ['Fail'], currentStatus: 'Success' }, lookup, ko))
      .toBe('알 수 없는 퀘스트 (69bbfae8): 실패 필요')
  })
  it('스토리 챕터의 단계를 기다리는 잠김 사유', () => {
    const withStep: NameLookup = { ...lookup, step: () => ({ chapterId: 'tour', chapterName: '여정', number: 4 }) }
    expect(lockReasonText({ kind: 'quest', questId: 's4', needStatuses: ['Success'], currentStatus: 'Locked' }, withStep, ko))
      .toBe('여정 4단계: 완료 필요')
  })
})

function quest(p: Partial<CatalogQuest> = {}): CatalogQuest {
  return {
    id: 'x', name: 'x', description: '', traderId: 'pk', side: 'Pmc', factionOnly: null, isVanilla: true, modName: null, imageUrl: null,
    minLevel: null, location: null, locationKey: null, requirements: [], prerequisites: [], unlocks: [], failsWhen: [], objectives: [],
    rewards: { started: [], success: [], fail: [] }, tags: [], ...p,
  }
}

const qp = (status: string, p: Partial<QuestProgress> = {}): QuestProgress =>
  ({ status, startTime: null, finishTime: null, lockReasons: [], objectives: {}, ...p })

describe('objectiveLines', () => {
  it('끝난 목표에 완료 표시', () => {
    const q = quest({ objectives: [
      { conditionId: 'a', conditionType: 'CounterCreator', text: 'Kill', targetName: null, targetCount: 3, prep: null },
      { conditionId: 'b', conditionType: 'HandoverItem', text: 'Hand', targetName: null, targetCount: 1, prep: null },
    ] })
    const lines = objectiveLines(q, qp('Started', { objectives: { a: { current: 1, target: 3, done: false }, b: { current: 1, target: 1, done: true } } }), en)
    expect(lines.map((l) => l.state)).toEqual([undefined, 'done'])
  })
})

describe('requirementLines', () => {
  const q = quest({ requirements: [
    { kind: 'level', value: 20, compare: '>=' },
    { kind: 'quest', questId: 'q1', needStatuses: ['Success'], availableAfterSec: 0, resolved: true },
    { kind: 'traderLoyalty', traderId: 'pk', value: 3, compare: '>=' },
  ] })

  it('잠기지 않은 퀘스트는 위키 문구 그대로', () => {
    expect(requirementLines(q, qp('Started'), lookup, en).every((l) => l.state === undefined)).toBe(true)
  })

  it('잠김 사유와 짝지은 조건만 미충족 + 현재 값, 짝 없는 사유는 끝에', () => {
    const lines = requirementLines(q, qp('Locked', { lockReasons: [
      { kind: 'quest', questId: 'q1', needStatuses: ['Success'], currentStatus: 'Started' },
      { kind: 'traderLoyalty', traderId: 'pk', need: 3, compare: '>=', current: 2 },
      { kind: 'faction', need: 'bear' },
    ] }), lookup, ko)
    expect(lines.map((l) => [l.state, l.aside ?? null])).toEqual([
      [undefined, null],
      ['unmet', null],
      ['unmet', '지금 2'],
      ['unmet', null],
    ])
    expect(lines[3].parts[0].text).toBe('BEAR 전용')
  })
})

describe('lockSummary', () => {
  it('첫 잠김 사유, 변수 조건을 막 채웠으면 조건 충족, 사유를 모르면 비운다', () => {
    const q = quest({ requirements: [{ kind: 'questGroup', traderId: 'pk', tier: 1, value: 1, compare: '>=', quests: [] }] })
    expect(lockSummary(q, qp('Locked', { lockReasons: [{ kind: 'level', need: 5, compare: '>=', current: 1 }] }), lookup, ko)).toBe('레벨 5 필요')
    expect(lockSummary(q, qp('Locked'), lookup, ko)).toBe('시작 조건 충족')
    expect(lockSummary(quest(), qp('Locked'), lookup, ko)).toBeNull()
  })
})

describe('requirementLines — 상인 등급 퀘스트 개수', () => {
  const q = quest({ requirements: [
    { kind: 'traderLoyalty', traderId: 'pk', value: 3, compare: '>=' },
    { kind: 'questGroup', traderId: 'pk', tier: 3, value: 3, compare: '>=', quests: [['q1'], ['q2', 'q3']] },
  ] })
  const reason = { kind: 'questGroup' as const, traderId: 'pk', tier: 3, need: 3, compare: '>=', current: 1 }
  it('못 채웠으면 그 줄에만 미충족과 현재 개수', () => {
    const lines = requirementLines(q, qp('Locked', { lockReasons: [reason] }), lookup, ko)
    expect(lines.map((l) => [l.state, l.aside])).toEqual([[undefined, undefined], ['unmet', '지금 1']])
  })
  it('이미 끝낸 퀘스트는 끝난 목표처럼 표시, 같이 세는 퀘스트는 하나만 끝내도', () => {
    const lines = requirementLines(q, qp('Locked', { lockReasons: [reason] }), lookup, ko, (id) => (id === 'q3' ? 'Success' : 'Started'))
    expect(lines[1].sub?.lines.map((l) => l.state)).toEqual([undefined, 'done'])
  })
})
