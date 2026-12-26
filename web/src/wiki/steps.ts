import type { Catalog, CatalogQuest, Objective, ObjectiveStep } from '../api/catalog'
import type { QuestProgress, QuestStatus } from '../api/progress'

// 스토리 챕터의 단계 계산. 서버가 하위 퀘스트의 목표를 챕터의 목표로 펼쳐 보내고 목표마다 step 을 붙인다.
// 거르는 함수는 목표만 줄인 퀘스트를 돌려준다 — 상세·지도·가이드 창이 받은 퀘스트를 그대로 그리면 가린 단계가 새지 않는다.
// 단계가 없는 일반 퀘스트는 받은 객체를 그대로 돌려준다.

export function hasSteps(q: CatalogQuest): boolean {
  return q.objectives.some((o) => o.step != null)
}

export function stepCount(q: CatalogQuest): number {
  return new Set(q.objectives.map((o) => o.step?.questId).filter(Boolean)).size
}

function keep(q: CatalogQuest, test: (stepId: string) => boolean): CatalogQuest {
  return hasSteps(q) ? { ...q, objectives: q.objectives.filter((o) => o.step == null || test(o.step.questId)) } : q
}

/** 위키 기본: 첫 단계만 (프로필을 모르는 화면이라 진행이 없는 것으로 본다) */
export function firstStep(q: CatalogQuest): CatalogQuest {
  const first = q.objectives.find((o) => o.step != null)?.step?.questId
  return keep(q, (id) => id === first)
}

/** 실패 계열은 고르지 않은 갈래라 진행한 단계로 치지 않는다 */
const REACHED = new Set<QuestStatus>(['AvailableForStart', 'Started', 'AvailableForFinish', 'Success'])

/** 현황 기본: 진행한 단계까지 */
export function reachedSteps(q: CatalogQuest, qp: QuestProgress): CatalogQuest {
  return keep(q, (id) => REACHED.has(qp.steps?.[id] ?? 'Locked'))
}

/** 지금 할 수 있는 목표인가. 스토리 챕터는 진행 중인 단계만, 일반 퀘스트의 목표는 항상 참 (서버 RaidNeeds.IsActive 와 같은 규칙) */
export function isActiveObjective(o: Objective, qp: QuestProgress): boolean {
  return o.step == null || qp.steps?.[o.step.questId] === 'Started'
}

/** 레이드준비의 가이드 창: 진행 중인 단계만 */
export function activeSteps(q: CatalogQuest, qp: QuestProgress): CatalogQuest {
  return keep(q, (id) => qp.steps?.[id] === 'Started')
}

export interface StepGroup {
  /** null = 단계가 없는 목표(일반 퀘스트) */
  step: ObjectiveStep | null
  /** 받은 목표 배열에서의 위치 — 화면이 미리 만든 목표 줄을 단계별로 나눌 때 쓴다 */
  indexes: number[]
}

export function groupBySteps(objectives: Objective[]): StepGroup[] {
  const groups = new Map<string, StepGroup>()
  objectives.forEach((o, i) => {
    const key = o.step?.questId ?? ''
    const g = groups.get(key)
    if (g) g.indexes.push(i)
    else groups.set(key, { step: o.step ?? null, indexes: [i] })
  })
  return [...groups.values()]
}

/** 단계인 하위 퀘스트가 속한 챕터와 번호 */
export interface StepRef {
  chapterId: string
  chapterName: string
  number: number
}

const refs = new WeakMap<Catalog, Map<string, StepRef>>()

/** 하위 퀘스트 ID → 챕터와 단계 번호. 카탈로그마다 한 번만 만든다. */
export function stepRef(catalog: Catalog, id: string): StepRef | undefined {
  let map = refs.get(catalog)
  if (!map) {
    map = new Map()
    for (const q of Object.values(catalog.quests)) {
      for (const o of q.objectives) {
        if (o.step) map.set(o.step.questId, { chapterId: q.id, chapterName: q.name, number: o.step.number })
      }
    }
    refs.set(catalog, map)
  }
  return map.get(id)
}
