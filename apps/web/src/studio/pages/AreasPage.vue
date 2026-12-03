<script setup lang="ts">
import PlaceholderPage from '@shared/components/PlaceholderPage.vue'
import { useTerms } from '@shared/terms/useTerms'
const { t } = useTerms()
</script>

<template>
  <PlaceholderPage :title="`${t('places', { capitalize: true })} & ${t('chapters')}`" :phase="3" :summary="`Draw each ${t('place')} on the offline map and list every ${t('chapter')} with its dates, ${t('place')} and ${t('companion')}.`" />
</template>
