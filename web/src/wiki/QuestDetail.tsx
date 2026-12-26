import type { ReactNode } from 'react'
import type { Catalog, CatalogQuest, Reward } from '../api/catalog'
import type { QuestStatus } from '../api/progress'
import { useT } from '../i18n/I18nContext'
import type { UiKey } from '../i18n/index'
import { BranchWarning } from './BranchWarning'
import type { BranchInfo, NameLookup } from './derive'
import { endingLabel, formatInt, formatObjective, formatRequirement, formatReward, missingQuestName, stepName } from './format'
import { LineList, type ListLine } from './LineList'
import { prepCount } from './prep'
import { groupBySteps } from './steps'
import type { StepReveal } from './useStepReveal'

interface QuestDetailProps {
  quest: CatalogQuest
  catalog: Catalog
  lookup: NameLookup
  /** 택일 분기 정보. 분기가 없는 퀘스트는 undefined */
  branch?: BranchInfo
  onOpenDescription(questId: string): void
  onOpenPrep(questId: string): void
  onOpenMap(questId: string): void
  onJump(questId: string): void
  /** 진행현황용: 카운터·완료 표시를 얹은 목표 줄. 없으면 카탈로그 그대로 */
  objectiveLines?: ListLine[]
  /** 진행현황용: 미충족 표시를 얹은 시작 조건 줄. 없으면 카탈로그 그대로 */
  requirementLines?: ListLine[]
  /** 버튼 줄의 위치정보 버튼 바로 뒤에 덧붙일 것 (진행현황의 "위키에서 보기"). 상인·출처 글은 그 뒤 오른쪽 끝 */
  actions?: ReactNode
  /** 하위 퀘스트 수. 있으면 연계 영역의 각 후속 옆에 그 퀘스트의 수. 없으면 숫자 없이 */
  followups?: Followups
  /** 스토리 챕터의 "전체 보기". quest 는 이미 보일 단계만 남긴 것을 받는다 */
  reveal?: StepReveal
  /** 진행현황용: 단계의 상태. 실패한 갈래를 소제목에 적는다 */
  stepStatus?(stepId: string): QuestStatus | undefined
}

/** 위키는 프로필과 무관한 전체 수(total), 진행현황은 아직 남은 것만 센 수(remaining) — derive.followupCounts */
export interface Followups {
  counts: ReadonlyMap<string, number>
  kind: 'remaining' | 'total'
}

/** (d) 펼친 행. 2열 [목표·시작 조건] [보상] + 전폭 푸터 [연계]. 설명 본문은 여기 없음 — 팝업 (§1.2 d, e). */
export function QuestDetail({
  quest, catalog, lookup, branch, onOpenDescription, onOpenPrep, onOpenMap, onJump, objectiveLines, requirementLines, actions, followups,
  reveal, stepStatus,
}: QuestDetailProps) {
  const t = useT()
  const meta = [
    lookup.traderName(quest.traderId),
    quest.minLevel !== null ? t('detail.minLevel', { n: quest.minLevel }) : null,
    quest.factionOnly === 'bear' ? t('detail.bearOnly') : quest.factionOnly === 'usec' ? t('detail.usecOnly') : null,
    quest.isVanilla
      ? (quest.overriddenBy ? t('tag.overriddenTitle') : t('detail.vanilla'))
      : (quest.modName ?? t('detail.mod')),
  ].filter(Boolean).join(' · ')
  const hasDescription = quest.description.trim() !== ''
  const prepN = prepCount(quest)
  const hasLocations = quest.objectives.some((o) => (o.locations ?? []).length > 0)
  const hasRelated = quest.prerequisites.length > 0 || quest.unlocks.length > 0

  return (
    <div className="qc-detail">
      <div className="qc-detail__bar">
        <button
          type="button"
          className="qc-btn"
          disabled={!hasDescription}
          title={hasDescription ? undefined : t('detail.noDescription')}
          onClick={() => onOpenDescription(quest.id)}
        >
          {t('detail.description')}
        </button>
        <button
          type="button"
          className="qc-btn"
          disabled={prepN === 0}
          title={prepN === 0 ? t('prep.none') : undefined}
          onClick={() => onOpenPrep(quest.id)}
        >
          {t('prep.button')}
        </button>
        <button
          type="button"
          className="qc-btn"
          disabled={!hasLocations}
          title={hasLocations ? undefined : t('map.none')}
          onClick={() => onOpenMap(quest.id)}
        >
          {t('map.button')}
        </button>
        {actions}
        <span className="qc-detail__meta">{meta}</span>
      </div>
      {branch && <BranchWarning branch={branch} catalog={catalog} lookup={lookup} onJump={onJump} />}
      <div className="qc-detail__grid">
        <section>
          <h4 className="qc-detail__h">{t('detail.objectives')}</h4>
          <ObjectiveList
            quest={quest} lines={objectiveLines ?? quest.objectives.map((o) => formatObjective(o, t))}
            reveal={reveal} stepStatus={stepStatus} onJump={onJump}
          />
          <h4 className="qc-detail__h">{t('detail.requirements')}</h4>
          <LineList lines={requirementLines ?? quest.requirements.map((r) => formatRequirement(r, lookup, t))} empty={t('detail.noRequirements')} onJump={onJump} />
        </section>
        <section>
          <h4 className="qc-detail__h">{t('detail.rewards')}</h4>
          <LineList lines={quest.rewards.success.map((r) => formatReward(r, lookup, t))} empty={t('detail.noRewards')} onJump={onJump} />
          <ExtraRewards titleKey="detail.rewardsStarted" rewards={quest.rewards.started} lookup={lookup} onJump={onJump} />
          <ExtraRewards titleKey="detail.rewardsFail" rewards={quest.rewards.fail} lookup={lookup} onJump={onJump} />
        </section>
      </div>
      {hasRelated
        ? <RelatedQuests quest={quest} catalog={catalog} lookup={lookup} onJump={onJump} followups={followups} />
        : quest.tags.includes('isolated') && <p className="qc-detail__note qc-detail__foot">{t('detail.isolated')}</p>}
    </div>
  )
}

interface ObjectiveListProps extends Pick<QuestDetailProps, 'quest' | 'reveal' | 'stepStatus' | 'onJump'> {
  /** quest.objectives 와 같은 순서 */
  lines: ListLine[]
}

/** 목표 목록. 스토리 챕터는 단계마다 소제목을 붙이고 아래에 "전체 보기" 버튼을 둔다. */
function ObjectiveList({ quest, lines, reveal, stepStatus, onJump }: ObjectiveListProps) {
  const t = useT()
  if (!reveal) return <LineList lines={lines} empty={t('detail.noObjectives')} onJump={onJump} />
  return (
    <>
      {quest.objectives.length === 0 && <p className="qc-detail__note">{t('detail.noStepsYet')}</p>}
      {groupBySteps(quest.objectives).map(({ step, indexes }) => (
        <div key={step?.questId ?? ''} className="qc-step">
          {step && (
            <h5 className="qc-step__h">
              {t('detail.step', { n: step.number })}
              {step.ending && <span className="qc-tag qc-tag--branch" title={t('tag.endingRouteTitle')}>{endingLabel(step.ending, t)}</span>}
              {stepStatus?.(step.questId) === 'Fail' && <span className="qc-muted"> · {t('status.Fail')}</span>}
            </h5>
          )}
          <LineList lines={indexes.map((i) => lines[i])} empty="" onJump={onJump} />
        </div>
      ))}
      {reveal.hidden > 0 && (
        <button type="button" className="qc-btn qc-step__more" aria-expanded={reveal.open} onClick={reveal.onToggle}>
          {reveal.open ? t('detail.hideSteps') : t('detail.showAllSteps', { n: reveal.hidden })}
        </button>
      )}
    </>
  )
}

interface ExtraRewardsProps {
  titleKey: UiKey                          // detail.rewardsStarted | detail.rewardsFail ({n} = 개수)
  rewards: Reward[]
  lookup: NameLookup
  onJump(questId: string): void
}

/** started/fail 보상은 비어 있지 않을 때만, 접힌 채로 (§1.2 d) */
function ExtraRewards({ titleKey, rewards, lookup, onJump }: ExtraRewardsProps) {
  const t = useT()
  if (rewards.length === 0) return null
  return (
    <details className="qc-extra">
      <summary>{t(titleKey, { n: rewards.length })}</summary>
      <LineList lines={rewards.map((r) => formatReward(r, lookup, t))} empty="" onJump={onJump} />
    </details>
  )
}

type RelatedProps = Pick<QuestDetailProps, 'quest' | 'catalog' | 'lookup' | 'onJump'>

/** 연계는 제목 없이 구분선 아래 [선행] [후속] 두 열로만 (§1.2 d) */
function RelatedQuests({ quest, catalog, lookup, onJump, followups }: RelatedProps & { followups?: Followups }) {
  return (
    <div className="qc-detail__foot">
      <div className="qc-related">
        <RelatedColumn labelKey="detail.prereq" ids={quest.prerequisites} quest={quest} catalog={catalog} lookup={lookup} onJump={onJump} />
        <RelatedColumn labelKey="detail.unlocks" ids={quest.unlocks} quest={quest} catalog={catalog} lookup={lookup} onJump={onJump} followups={followups} />
      </div>
    </div>
  )
}

/** `followups` 가 있으면(후속 열만) 링크 뒤에 그 퀘스트의 하위 퀘스트 수. 0 은 비운다 — 막다른 퀘스트 */
function RelatedColumn({ labelKey, ids, quest, catalog, lookup, onJump, followups }: RelatedProps & { labelKey: UiKey; ids: string[]; followups?: Followups }) {
  const t = useT()
  if (ids.length === 0) return null
  const countOf = (id: string) => followups?.counts.get(id) ?? 0
  return (
    <div className="qc-related__col">
      <div className="qc-related__k">{t(labelKey)}</div>
      {ids.map((id) => {
        const target = catalog.quests[id]
        const step = lookup.step?.(id)
        if (step) return <button key={id} type="button" className="qc-link" onClick={() => onJump(step.chapterId)}>{stepName(step, t)}</button>
        if (!target) return <span key={id} className={lookup.isHidden?.(id) ? 'qc-muted' : 'qc-warn'}>{missingQuestName(id, lookup, t)}</span>
        return (
          <button key={id} type="button" className="qc-link" onClick={() => onJump(id)}>
            {target.name}
            {target.traderId !== quest.traderId && <span className="qc-related__who">{lookup.traderName(target.traderId)}</span>}
            {followups && countOf(id) > 0 && (
              <span className="qc-related__n">{t(followups.kind === 'remaining' ? 'followups.remaining' : 'followups.total', { n: formatInt(countOf(id)) })}</span>
            )}
          </button>
        )
      })}
    </div>
  )
}
