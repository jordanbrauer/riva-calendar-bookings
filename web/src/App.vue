<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { getHealth } from './api'

const status = ref('…')

onMounted(async () => {
  try {
    status.value = (await getHealth()).status
  } catch {
    status.value = 'unreachable'
  }
})
</script>

<template>
  <main>
    <h1>ASP.NET Core + Vue</h1>
    <p>API status: <strong data-testid="api-status">{{ status }}</strong></p>
  </main>
</template>
