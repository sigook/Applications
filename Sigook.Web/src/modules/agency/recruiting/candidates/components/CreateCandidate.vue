<template>
  <div class="p-3">
    <b-loading v-model="isLoading"></b-loading>
    <form @submit.prevent="submit">
      <b-steps v-model="activeStep" animated mobile-mode="compact" :has-navigation="false">
        <b-step-item step="1" label="Basic" :clickable="false">
          <div class="columns is-multiline">
            <div class="column is-12">
              <b-field :type="errors.name ? 'is-danger' : ''" :message="errors.name">
                <template #label>
                  Full Name <span class="has-text-danger">*</span>
                </template>
                <b-input type="text" v-model="name" />
              </b-field>
            </div>
            <div class="column is-12">
              <b-field :type="errors.email ? 'is-danger' : ''" :message="errors.email">
                <template #label>
                  Email <span class="has-text-danger">*</span>
                </template>
                <b-input type="email" v-model="email" />
              </b-field>
            </div>
            <div class="column is-12">
              <PhoneInput ref="phoneComponent" label="Phone" :required="true" :defaultValue="phoneNumber"
                @formattedPhone="(phone) => phoneNumber = phone ?? ''" />
            </div>
            <div class="column is-12">
              <AddressComponent ref="addressComponent" v-model:model="location" :require-postal-code="false"
                @isLoading="(value: boolean) => isLoading = value" />
            </div>
            <div class="column is-12">
              <b-field :type="sourceError ? 'is-danger' : ''" :message="sourceError">
                <template #label>
                  Source <span class="has-text-danger">*</span>
                </template>
                <b-select v-model="candidate.sourceId" expanded placeholder="Select a source">
                  <option v-for="(item, index) in sourceList" :value="item.id" :key="'sourceItem' + index">{{ item.value }}
                  </option>
                </b-select>
              </b-field>
            </div>
            <div v-if="agencies.length > 1" class="column is-12">
              <b-field>
                <template #label>
                  Agency <span class="has-text-danger">*</span>
                </template>
                <b-select v-model="agencyId" name="agency" expanded>
                  <option v-for="agency in agencies" :key="agency.id" :value="agency.id">{{ agency.name }}</option>
                </b-select>
              </b-field>
            </div>
            <div class="column is-12 mt-5">
              <b-field class="file is-primary" :class="{ 'has-name': !!file }">
                <b-upload v-model="file" class="file-label" accept=".pdf,.doc,.docx" rounded>
                  <span class="file-cta">
                    <b-icon class="file-icon" icon="upload"></b-icon>
                    <span class="file-label">{{ file ? file.name : "Click to upload" }}</span>
                  </span>
                </b-upload>
              </b-field>
            </div>
          </div>
          <div class="step-navigation-buttons">
            <span></span>
            <b-button type="is-primary" @click="validateAndGoToStep(1)">Next</b-button>
          </div>
        </b-step-item>
        <b-step-item step="2" label="Additionals" :clickable="false">
          <div class="">
            <b-field label="Skills (Press enter to add)">
              <b-taginput v-model="candidate.skills" :maxlength="20" open-on-focus icon="label" placeholder="Add Skills" allow-new>
              </b-taginput>
            </b-field>
          </div>
          <div class="">
            <b-field label="Status">
              <b-select v-model="candidate.residencyStatus" expanded placeholder="Select a residency status">
                <option v-for="(item, index) in residencyList" :key="'residency' + index" :value="item">{{ item }}
                </option>
              </b-select>
            </b-field>
          </div>
          <div class="">
            <b-field label="Gender">
              <b-select v-model="candidate.gender" expanded placeholder="Select a gender">
                <option v-for="item in genders" v-bind:key="item.id" :value="item">{{ item.value }}</option>
              </b-select>
            </b-field>
          </div>
          <div class="">
            <b-field label="Has Vehicle">
              <b-switch v-model="candidate.hasVehicle" :true-value="true" :false-value="false">
                {{ candidate.hasVehicle ? "Yes" : "No" }}
              </b-switch>
            </b-field>
          </div>
          <div class="step-navigation-buttons">
            <b-button @click="goToPreviousStep()">Previous</b-button>
            <b-button type="is-primary" native-type="submit">Create</b-button>
          </div>
        </b-step-item>
      </b-steps>
    </form>
  </div>
</template>

<script setup lang="ts">
import { ref, reactive, computed, watch, useTemplateRef } from 'vue';
import { useForm, useField } from 'vee-validate';
import * as yup from 'yup';
import PhoneInput from "@/shared/ui/PhoneInput.vue";
import AddressComponent from '@/shared/ui/Address.vue';
import { showAlertError, showAlertSuccess } from "@/shared/utils/toast";
import { generateFileName } from "@/shared/utils/fileNaming";
import { getGenders, getSources } from "@/shared/api/catalogApi";
import { residencyList } from "@/shared/constants/catalog";
import { createAgencyCandidate } from "@/modules/agency/recruiting/candidates/api";
import { useAgencyStore } from '@/modules/agency/store';
import type { CreateCandidateModel } from '@/modules/agency/recruiting/candidates/types';
import type { Source, Gender, LocationModel } from "@/shared/types/common";

const emit = defineEmits<(e: 'onClose', value: boolean) => void>();

const schema = yup.object({
  name: yup.string().required('Full name is required').min(2).max(60),
  email: yup.string().required('Email is required').email('Invalid email').min(6).max(50),
});

const { errors: formErrors, validateField, handleSubmit } = useForm({
  validationSchema: schema,
  initialValues: { name: '', email: '' },
});

const { value: name } = useField<string>('name');
const { value: email } = useField<string>('email');

const interacted = reactive<Record<string, boolean>>({});
watch(name, () => { interacted.name = true; });
watch(email, () => { interacted.email = true; });

const errors = computed(() => {
  const out: Record<string, string> = {};
  for (const key of Object.keys(formErrors.value)) {
    out[key] = interacted[key] ? (formErrors.value[key as keyof typeof formErrors.value] || '') : '';
  }
  return out;
});

function markInteracted(fields: string[]) {
  for (const f of fields) interacted[f] = true;
}

const agencyStore = useAgencyStore();
const agencies = computed(() => agencyStore.agencies);
const agencyId = ref<string | null>(agencies.value.at(0)?.id ?? null);
watch(agencies, (list) => {
  if (!agencyId.value) agencyId.value = list.at(0)?.id ?? null;
});

const activeStep = ref(0);
const isLoading = ref(false);
const genders = ref<Gender[]>([]);
const sourceList = ref<Source[]>([]);
const sourceError = ref('');
const phoneNumber = ref('');
const phoneComponent = useTemplateRef<InstanceType<typeof PhoneInput>>('phoneComponent');
const addressComponent = useTemplateRef<InstanceType<typeof AddressComponent>>('addressComponent');
const location = ref<LocationModel>({ address: '', postalCode: '', city: null });
const candidate = reactive<{
  phoneNumbers: { phoneNumber: string }[];
  skills: string[];
  sourceId: string | null;
  gender: Gender | null;
  hasVehicle: boolean;
  residencyStatus: string | null;
}>({
  phoneNumbers: [],
  skills: [],
  sourceId: null,
  gender: null,
  hasVehicle: false,
  residencyStatus: null,
});
const file = ref<File | null>(null);

watch(() => candidate.sourceId, () => { sourceError.value = ''; });

async function validateStep1(): Promise<boolean> {
  const fields = ['name', 'email'];
  markInteracted(fields);
  const results = await Promise.all(fields.map((f) => validateField(f as Parameters<typeof validateField>[0])));
  const fieldsValid = results.every((r) => r.valid);
  const phoneValid = phoneComponent.value ? await phoneComponent.value.validatePhone() : false;
  const addressValid = addressComponent.value ? await addressComponent.value.validateAddress() : false;
  sourceError.value = candidate.sourceId ? '' : 'Source is required';
  return fieldsValid && phoneValid && addressValid && !sourceError.value;
}

async function validateAndGoToStep(currentStep: number) {
  let valid = false;
  if (currentStep === 1) {
    valid = await validateStep1();
  }
  if (valid) {
    activeStep.value++;
  } else {
    showAlertError('Please make sure all required fields are filled out correctly');
  }
}

function goToPreviousStep() {
  if (activeStep.value > 0) activeStep.value--;
}

function submit() {
  void handleSubmit(async (values) => {
    const phoneValid = phoneComponent.value ? await phoneComponent.value.validatePhone() : false;
    if (!phoneValid) {
      activeStep.value = 0;
      showAlertError('Please make sure all required fields are filled out correctly');
      return;
    }
    await submitCandidate(values);
  })();
}

async function submitCandidate(values: Pick<CreateCandidateModel, 'name' | 'email'>) {
  isLoading.value = true;
  const payload: CreateCandidateModel = {
    name: values.name,
    email: values.email,
    address: location.value.address,
    postalCode: location.value.postalCode || undefined,
    city: location.value.city ? { id: location.value.city.id, value: location.value.city.value } : null,
    skills: candidate.skills.map((s: string) => ({ skill: s })),
    phoneNumbers: phoneNumber.value ? [{ phoneNumber: phoneNumber.value }] : [],
    sourceId: candidate.sourceId,
    gender: candidate.gender,
    hasVehicle: candidate.hasVehicle,
    residencyStatus: candidate.residencyStatus,
    fileName: file.value ? generateFileName('Resume', file.value.name) : null,
    agencyId: agencyId.value,
  };
  try {
    await createAgencyCandidate(payload, file.value);
    isLoading.value = false;
    showAlertSuccess("Created");
    emit('onClose', true);
  } catch (error) {
    isLoading.value = false;
    showAlertError(error);
  }
}

void (async () => {
  try {
    [genders.value, sourceList.value] = await Promise.all([getGenders(), getSources()]);
  } catch (error) {
    showAlertError(error);
  }
})();
</script>

<style lang="scss" scoped>
.step-navigation-buttons {
  display: flex;
  justify-content: space-between;
  align-items: center;
  margin-top: 20px;
  padding-top: 20px;
  border-top: 1px solid #e0e0e0;
}
</style>
