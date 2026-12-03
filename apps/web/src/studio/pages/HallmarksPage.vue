<script setup lang="ts">
import PlaceholderPage from '@shared/components/PlaceholderPage.vue'
import { useTerms } from '@shared/terms/useTerms'
const { t } = useTerms()
</script>

<template>
  <PlaceholderPage :title="t('hallmarks', { capitalize: true })" :phase="2" :summary="`The big moments: add, edit and star ${t('hallmarks')}, and link photos and ${t('entries')} to them.`" />
</template>
