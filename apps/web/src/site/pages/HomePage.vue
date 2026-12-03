<script setup lang="ts">
import PlaceholderPage from '@shared/components/PlaceholderPage.vue'
import { useTerms } from '@shared/terms/useTerms'

const { t } = useTerms()
</script>

<template>
  <PlaceholderPage :title="'This week'" :phase="4" :summary="`The latest ${t('entry')}, where they are right now, progress through the ${t('journey')} by ${t('chapter')}, starred ${t('hallmarks')} and this week's photos.`" />
</template>
