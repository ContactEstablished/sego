<script setup lang="ts">
import PlaceholderPage from '@shared/components/PlaceholderPage.vue'
import { useTerms } from '@shared/terms/useTerms'
const { t } = useTerms()
</script>

<template>
  <PlaceholderPage :title="t('entries', { capitalize: true })" :phase="2" :summary="`Paste a ${t('entry')} or drop an email file, attach photos, and preview it. Listed by week.`" />
</template>
