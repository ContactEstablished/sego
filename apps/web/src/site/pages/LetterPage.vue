<script setup lang="ts">
import PlaceholderPage from '@shared/components/PlaceholderPage.vue'
import { useTerms } from '@shared/terms/useTerms'
defineProps<{ week: string }>()
const { t } = useTerms()
</script>

<template>
  <PlaceholderPage :title="`${t('entry', { capitalize: true })} for week ${week}`" :phase="2" :summary="`The weekly ${t('entry')} with its photos, any ${t('hallmark')}, and a voice note.`" />
</template>
