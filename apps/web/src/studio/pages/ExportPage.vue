<script setup lang="ts">
import PlaceholderPage from '@shared/components/PlaceholderPage.vue'
import { useTerms } from '@shared/terms/useTerms'
const { t } = useTerms()
</script>

<template>
  <PlaceholderPage :title="'Export'" :phase="4" :summary="'Build the Family or Public edition of the site into the library folder, ready to upload or copy.'" />
</template>
