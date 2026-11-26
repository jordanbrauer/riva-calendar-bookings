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
  <main class="mx-auto flex min-h-screen max-w-3xl flex-col justify-center gap-4 p-6">
    <h1 class="text-3xl font-semibold tracking-tight text-slate-900 dark:text-slate-100">
      ASP.NET Core + Vue
    </h1>
    <p class="text-base text-slate-600 dark:text-slate-400">
      API status:
      <strong data-testid="api-status" class="font-semibold text-emerald-600 dark:text-emerald-400">
        {{ status }}
      </strong>
    </p>
  </main>
</template>
