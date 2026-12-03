<script setup lang="ts">
import PlaceholderPage from '@shared/components/PlaceholderPage.vue'
import { useTerms } from '@shared/terms/useTerms'
const { t } = useTerms()
</script>

<template>
  <PlaceholderPage :title="'Inbox'" :phase="1" :summary="`New photos and videos from every source, grouped by week. Select items to star them as ${t('hallmarks')}, set who can see them, or add them to a ${t('entry')}.`" />
</template>
