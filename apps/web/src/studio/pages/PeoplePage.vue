<script setup lang="ts">
import PlaceholderPage from '@shared/components/PlaceholderPage.vue'
import { useTerms } from '@shared/terms/useTerms'
const { t } = useTerms()
</script>

<template>
  <PlaceholderPage :title="'People & privacy'" :phase="1" :summary="'Everyone who appears in the journey, and whose names stay hidden in the Public edition.'" />
</template>
