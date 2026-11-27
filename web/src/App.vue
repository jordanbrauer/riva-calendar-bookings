<script setup lang="ts">
import { CheckCircleIcon, ExclamationTriangleIcon } from '@heroicons/vue/24/outline'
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
    <p class="flex items-center gap-2 text-base text-slate-600 dark:text-slate-400">
      <component
        :is="status === 'ok' ? CheckCircleIcon : ExclamationTriangleIcon"
        aria-hidden="true"
        class="size-5"
        :class="
          status === 'ok'
            ? 'text-emerald-600 dark:text-emerald-400'
            : 'text-amber-600 dark:text-amber-400'
        "
      />
      API status:
      <strong data-testid="api-status" class="font-semibold text-slate-900 dark:text-slate-100">
        {{ status }}
      </strong>
    </p>
  </main>
</template>
