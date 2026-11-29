<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import ErrorBanner from '@/components/ErrorBanner.vue'
import { identityApi } from '@/api'
import { STAGES, type ProfileResponse } from '@/api/types'
import { emptyProfileForm, formToUpdate, profileToForm, type ProfileForm } from '@/lib/profileForm'
import { useFormErrors } from '@/lib/useFormErrors'
import { useAuthStore } from '@/stores/auth'

const auth = useAuthStore()
const errors = useFormErrors()
const role = computed(() => auth.user?.role ?? 'Founder')

const form = ref<ProfileForm>(emptyProfileForm())
const profile = ref<ProfileResponse | null>(null)
const loading = ref(true)
const saving = ref(false)
const saved = ref(false)

function apply(p: ProfileResponse) {
  profile.value = p
  form.value = profileToForm(p)
}

onMounted(async () => {
  try {
    apply(await identityApi.getProfile())
  } catch (err) {
    errors.capture(err)
  } finally {
    loading.value = false
  }
})

async function save() {
  errors.reset()
  saved.value = false
  saving.value = true
  try {
    apply(await identityApi.updateProfile(formToUpdate(role.value, form.value)))
    if (auth.user && profile.value) auth.user.displayName = profile.value.displayName
    saved.value = true
  } catch (err) {
    errors.capture(err)
  } finally {
    saving.value = false
  }
}

const fe = (key: string) => errors.fields.value[key]
</script>

<template>
  <div class="card">
    <div class="mb-4 flex items-baseline justify-between">
      <h1 class="text-xl font-semibold">My profile</h1>
      <span v-if="profile" class="text-sm text-slate-600" data-test="completeness"
        >Completeness: {{ profile.completeness }}%</span
      >
    </div>
    <ErrorBanner :message="errors.message.value" :correlation-id="errors.correlationId.value" />
    <p v-if="loading" class="text-sm text-slate-500">Loading...</p>
    <form v-else class="space-y-4" @submit.prevent="save">
      <label class="label"
        >Name <input v-model="form.displayName" maxlength="100" class="input" />
        <span v-if="fe('displayName')" class="field-error">{{ fe('displayName') }}</span>
      </label>
      <label class="label"
        >City <input v-model="form.city" maxlength="80" class="input" />
        <span v-if="fe('city')" class="field-error">{{ fe('city') }}</span>
      </label>
      <label class="label"
        >Bio <textarea v-model="form.bio" rows="3" maxlength="2000" class="input" />
        <span v-if="fe('bio')" class="field-error">{{ fe('bio') }}</span>
      </label>

      <fieldset v-if="role === 'Founder'" class="space-y-4 border-t border-slate-200 pt-4">
        <legend class="text-sm font-semibold">Startup</legend>
        <label class="label"
          >Startup name <input v-model="form.startupName" maxlength="120" class="input" />
          <span v-if="fe('founder.startupName')" class="field-error">{{ fe('founder.startupName') }}</span>
        </label>
        <div class="grid grid-cols-1 gap-4 sm:grid-cols-3">
          <label class="label"
            >Sector <input v-model="form.sector" maxlength="60" placeholder="AgriTech" class="input" />
            <span v-if="fe('founder.sector')" class="field-error">{{ fe('founder.sector') }}</span>
          </label>
          <label class="label"
            >Stage
            <select v-model="form.stage" class="input">
              <option value="">(not set)</option>
              <option v-for="s in STAGES" :key="s" :value="s">{{ s }}</option>
            </select>
            <span v-if="fe('founder.stage')" class="field-error">{{ fe('founder.stage') }}</span>
          </label>
          <label class="label"
            >Team size <input v-model="form.teamSize" type="number" min="1" max="100000" class="input" />
            <span v-if="fe('founder.teamSize')" class="field-error">{{ fe('founder.teamSize') }}</span>
          </label>
        </div>
        <label class="label"
          >Offers (comma-separated: what you can give)
          <input v-model="form.offers" placeholder="IoT hardware, Field sales" class="input" />
          <span v-if="fe('founder.offers')" class="field-error">{{ fe('founder.offers') }}</span>
        </label>
        <label class="label"
          >Asks (comma-separated: what you need)
          <input v-model="form.asks" placeholder="Backend development, GST compliance" class="input" />
          <span v-if="fe('founder.asks')" class="field-error">{{ fe('founder.asks') }}</span>
        </label>
      </fieldset>

      <fieldset v-if="role === 'Investor'" class="space-y-4 border-t border-slate-200 pt-4">
        <legend class="text-sm font-semibold">Investment focus</legend>
        <label class="label"
          >Sectors (comma-separated) <input v-model="form.sectors" placeholder="FinTech, AgriTech" class="input" />
          <span v-if="fe('investor.sectors')" class="field-error">{{ fe('investor.sectors') }}</span>
        </label>
        <div>
          <span class="label">Stages</span>
          <div class="mt-1 flex flex-wrap gap-3">
            <label v-for="s in STAGES" :key="s" class="flex items-center gap-1 text-sm">
              <input v-model="form.stages" type="checkbox" :value="s" /> {{ s }}
            </label>
          </div>
          <span v-if="fe('investor.stages')" class="field-error">{{ fe('investor.stages') }}</span>
        </div>
        <div class="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <label class="label"
            >Ticket min (INR) <input v-model="form.ticketMin" type="number" min="0" class="input" />
            <span v-if="fe('investor.ticketMin')" class="field-error">{{ fe('investor.ticketMin') }}</span>
          </label>
          <label class="label"
            >Ticket max (INR) <input v-model="form.ticketMax" type="number" min="0" class="input" />
            <span v-if="fe('investor.ticketMax')" class="field-error">{{ fe('investor.ticketMax') }}</span>
          </label>
        </div>
        <label class="label"
          >Geographies (comma-separated) <input v-model="form.geographies" placeholder="India" class="input" />
          <span v-if="fe('investor.geographies')" class="field-error">{{ fe('investor.geographies') }}</span>
        </label>
      </fieldset>

      <div class="flex items-center gap-3">
        <button type="submit" class="btn" :disabled="saving">{{ saving ? 'Saving...' : 'Save profile' }}</button>
        <span v-if="saved" class="text-sm text-green-700">Saved.</span>
        <RouterLink v-if="role === 'Founder'" to="/products/new" class="ml-auto text-sm text-indigo-700 hover:underline"
          >Next: add your product</RouterLink
        >
      </div>
    </form>
  </div>
</template>
