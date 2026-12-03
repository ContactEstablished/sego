<script setup lang="ts">
import PlaceholderPage from '@shared/components/PlaceholderPage.vue'
import { useTerms } from '@shared/terms/useTerms'

const { t } = useTerms()
</script>

<template>
  <PlaceholderPage :title="'Highlights'" :phase="6" :summary="`A full-screen replay of the whole ${t('journey')}: ${t('hallmarks')} only, every ${t('entry')}, or everything.`" />
</template>
