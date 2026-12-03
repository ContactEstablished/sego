<script setup lang="ts">
import PlaceholderPage from '@shared/components/PlaceholderPage.vue'
import { useTerms } from '@shared/terms/useTerms'

const { t } = useTerms()
</script>

<template>
  <PlaceholderPage :title="'Timeline'" :phase="2" :summary="`Everything, grouped by ${t('chapter')}, newest first. Filter to just ${t('entries')} or just ${t('hallmarks')}.`" />
</template>
