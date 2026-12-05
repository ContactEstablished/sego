import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { api } from '@shared/api/client'
import type { Job } from '@shared/api/types'

/**
 * Live import jobs. Loads recent jobs, then follows /api/jobs/stream (Server-Sent Events).
 * `onProgress` fires (throttled) whenever a job moves, so pages can refresh what they show.
 */
export function useJobs(onProgress?: () => void, throttleMs = 800) {
  const jobs = ref<Job[]>([])
  let source: EventSource | null = null
  let timer: ReturnType<typeof setTimeout> | null = null

  function upsert(job: Job) {
    const i = jobs.value.findIndex((j) => j.id === job.id)
    if (i >= 0) jobs.value.splice(i, 1, job)
    else jobs.value.unshift(job)
  }

  function notify() {
    if (!onProgress || timer) return
    timer = setTimeout(() => {
      timer = null
      onProgress()
    }, throttleMs)
  }

  async function load() {
    try {
      jobs.value = await api.get<Job[]>('/api/jobs')
    } catch {
      /* the page shows its own error for the main data; progress is best-effort */
    }
  }

  async function cancel(id: string) {
    await api.post(`/api/jobs/${id}/cancel`)
  }

  onMounted(() => {
    void load()
    source = new EventSource('/api/jobs/stream')
    source.addEventListener('job', (e) => {
      upsert(JSON.parse((e as MessageEvent<string>).data) as Job)
      notify()
    })
  })

  onBeforeUnmount(() => {
    source?.close()
    if (timer) clearTimeout(timer)
  })

  const active = computed(() => jobs.value.find((j) => j.status === 'Running' || j.status === 'Queued') ?? null)
  const latest = computed(() => jobs.value[0] ?? null)

  return { jobs, active, latest, cancel, reload: load }
}
