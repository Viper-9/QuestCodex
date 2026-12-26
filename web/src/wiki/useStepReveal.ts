import { useCallback, useState } from 'react'
import type { CatalogQuest } from '../api/catalog'
import { toggleMember } from './derive'
import { hasSteps, stepCount } from './steps'

/** 펼친 챕터의 "전체 보기" 버튼 상태 */
export interface StepReveal {
  /** 기본으로 가려지는 단계 수. 0 이면 버튼이 없다 */
  hidden: number
  open: boolean
  onToggle(): void
}

/**
 * 스토리 챕터의 "전체 보기"(스포일러 방지). narrow 는 기본으로 보일 단계만 남기는 함수(위키: 첫 단계, 현황: 진행한 단계까지).
 * 상세·지도·가이드 창에 같은 shown(q) 을 넘겨야 가린 단계가 새지 않는다. 저장하지 않으므로 새로 고치면 다시 가려진다.
 */
export function useStepReveal(narrow: (q: CatalogQuest) => CatalogQuest) {
  const [open, setOpen] = useState<ReadonlySet<string>>(() => new Set())
  const shown = useCallback((q: CatalogQuest) => (open.has(q.id) ? q : narrow(q)), [open, narrow])
  const revealOf = (q: CatalogQuest): StepReveal | undefined => (hasSteps(q)
    ? { hidden: stepCount(q) - stepCount(narrow(q)), open: open.has(q.id), onToggle: () => setOpen((prev) => toggleMember(prev, q.id)) }
    : undefined)
  return { shown, revealOf }
}
