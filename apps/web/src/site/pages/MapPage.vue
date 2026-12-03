<script setup lang="ts">
import PlaceholderPage from '@shared/components/PlaceholderPage.vue'
import { useTerms } from '@shared/terms/useTerms'

const { t } = useTerms()
</script>

<template>
  <PlaceholderPage :title="'Map'" :phase="3" :summary="`Every ${t('place')} served, by ${t('chapter')}, with photo clusters and starred ${t('hallmarks')}. Works offline.`" />
</template>
