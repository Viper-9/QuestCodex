import { describe, expect, it } from 'vitest'
import type { Catalog, CatalogQuest, Objective } from '../api/catalog'
import type { QuestProgress } from '../api/progress'
import { activeSteps, firstStep, groupBySteps, hasSteps, reachedSteps, stepCount, stepRef } from './steps'

const obj = (id: string, step?: [string, number]): Objective => ({
  conditionId: id, conditionType: 'CounterCreator', text: id, targetName: null, targetCount: null, prep: null,
  step: step ? { questId: step[0], number: step[1], locationKey: null } : null,
})
const quest = (id: string, objectives: Objective[]): CatalogQuest => ({
  id, name: id, description: '', traderId: 't', side: 'Pmc', factionOnly: null, isVanilla: true, modName: null, imageUrl: null,
  minLevel: null, location: null, requirements: [], prerequisites: [], unlocks: [], failsWhen: [], objectives,
  rewards: { started: [], success: [], fail: [] }, tags: [],
})
const tour = quest('tour', [obj('a1', ['s1', 1]), obj('a2', ['s1', 1]), obj('b', ['s2', 2]), obj('c', ['s3', 3]), obj('d', ['s4', 4])])
const plain = quest('plain', [obj('x'), obj('y')])
const qp = (steps?: Record<string, string>): QuestProgress => ({ status: 'Started', startTime: null, finishTime: null, lockReasons: [], objectives: {}, steps })
const ids = (q: CatalogQuest) => q.objectives.map((o) => o.conditionId)

describe('스토리 챕터의 단계', () => {
  it('일반 퀘스트는 그대로 돌려준다', () => {
    expect(hasSteps(plain)).toBe(false)
    expect(firstStep(plain)).toBe(plain)
    expect(reachedSteps(plain, qp())).toBe(plain)
    expect(activeSteps(plain, qp())).toBe(plain)
  })
  it('위키: 첫 단계만', () => {
    expect(ids(firstStep(tour))).toEqual(['a1', 'a2'])
    expect([stepCount(tour), stepCount(firstStep(tour))]).toEqual([4, 1])
  })
  it('현황: 잠긴 단계와 실패한 갈래는 뺀다', () => {
    const p = qp({ s1: 'Success', s2: 'Fail', s3: 'Started', s4: 'Locked' })
    expect(ids(reachedSteps(tour, p))).toEqual(['a1', 'a2', 'c'])
    expect(ids(activeSteps(tour, p))).toEqual(['c'])
  })
  it('단계 상태가 없으면 아무 단계도 보이지 않는다', () => {
    expect(ids(reachedSteps(tour, qp()))).toEqual([])
  })
  it('묶기: 거른 뒤에도 번호는 원래 번호', () => {
    const shown = reachedSteps(tour, qp({ s1: 'Success', s3: 'Started' }))
    expect(groupBySteps(shown.objectives).map((g) => [g.step?.number, g.indexes])).toEqual([[1, [0, 1]], [3, [2]]])
    expect(groupBySteps(plain.objectives)).toEqual([{ step: null, indexes: [0, 1] }])
  })
  it('stepRef: 하위 퀘스트 ID → 챕터와 번호', () => {
    const catalog = { quests: { tour, plain } } as unknown as Catalog
    expect(stepRef(catalog, 's3')).toEqual({ chapterId: 'tour', chapterName: 'tour', number: 3 })
    expect(stepRef(catalog, 'plain')).toBeUndefined()
  })
})
