<script setup lang="ts">
import { useAuthStore } from '@/stores/auth'
const auth = useAuthStore()
</script>

<template>
  <section class="space-y-6">
    <h1 class="text-3xl font-bold">Build your startup with feedback, matches and a plan</h1>
    <p class="text-slate-600">
      FounderOS gives your product feedback from several perspectives (AI and real founders), matches you with
      investors and other founders, and ends with an AI growth action plan and an Investor Readiness Score.
    </p>
    <ol class="list-decimal space-y-1 pl-6 text-sm text-slate-700">
      <li>Sign up and fill your profile (offers and asks).</li>
      <li>Add your product: category, target market and goals.</li>
      <li>Get AI analysis and perspective feedback, and meet matching founders and investors.</li>
      <li>Act on your growth plan and watch your readiness score.</li>
    </ol>
    <div class="flex gap-3">
      <template v-if="auth.isAuthenticated">
        <RouterLink to="/profile" class="btn">Go to my profile</RouterLink>
      </template>
      <template v-else>
        <RouterLink to="/register" class="btn">Create an account</RouterLink>
        <RouterLink to="/login" class="btn-secondary">Log in</RouterLink>
      </template>
    </div>
  </section>
</template>
