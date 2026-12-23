<template>
  <div id="app">
    <AppVersionToast v-model="isANewVersion" @update="updateAppVersion" />
    <div v-if="isCallback">
      <router-view />
    </div>
    <div v-else-if="isLogged" class="logged-layout">
      <SidebarLogged />
      <div class="logged-content">
        <router-view />
      </div>
    </div>
    <b-loading v-else-if="isAuthPending" :model-value="true" :can-cancel="false" />
    <div v-else-if="isLandingRoute" class="landing-page">
      <LandingBackground />
      <LandingHeader />
      <router-view />
      <LandingFooter />
      <LandingChatWidget v-if="chatEnabled" />
    </div>
    <div v-else class="web-layout">
      <header class="web-layout__bar">
        <router-link to="/" class="web-layout__brand" aria-label="Sigook home">
          <img src="@/assets/images/sm-logo.png" alt="Sigook" />
        </router-link>
      </header>
      <main class="web-layout__content">
        <router-view />
      </main>
    </div>
  </div>
</template>

<script setup lang="ts">
import { onMounted, onUnmounted, ref, computed, watch } from 'vue';
import { useRoute, type RouteLocationNormalizedLoaded } from 'vue-router';
import { useAppStore } from '@/app/stores/app';
import { useSecurityStore } from '@/app/stores/security';
import axios from 'axios';
import SidebarLogged from '@/app/layout/SidebarLogged.vue';
import LandingHeader from '@/modules/landing/layout/Header.vue';
import LandingFooter from '@/modules/landing/layout/Footer.vue';
import LandingBackground from '@/modules/landing/layout/GlobalBackground.vue';
import AppVersionToast from '@/modules/landing/layout/AppVersionToast.vue';
import LandingChatWidget from '@/modules/landing/layout/ChatWidget.vue';

const route = useRoute();
const appStore = useAppStore();
const securityStore = useSecurityStore();

const isANewVersion = ref(false);
const isLogged = ref(false);
const chatEnabled = import.meta.env.VUE_APP_CHAT_ENABLED === 'true';

const isCallback = computed(() => route.name === 'callback' || route.meta.layout === 'auth');
const isAuthPending = computed(() => !!route.meta.requiresAuth);
const isLandingRoute = computed(() =>
  route.meta.layout === 'landing'
  || (route.meta.layout === 'landing-anonymous' && !securityStore.user)
);

const MOBILE_REGEX = /Android|iPhone|iPod|BlackBerry/i;
const VERSION_CHECK_INTERVAL_MS = 5 * 60 * 1000;
const runningVersion = `v${document.querySelector<HTMLMetaElement>('meta[name="build"]')?.content ?? ''}`;

let versionIntervalId: ReturnType<typeof setInterval> | null = null;

async function getAppVersion() {
  try {
    const { data } = await axios.get<{ version: string }>('/version.json', { params: { t: Date.now() } });
    if (data.version !== runningVersion) {
      isANewVersion.value = true;
    }
  } catch {
    return;
  }
}

function onVisibilityChange() {
  if (document.visibilityState === 'visible') {
    void getAppVersion();
  }
}

async function updateAppVersion() {
  if ('caches' in window) {
    const names = await caches.keys();
    await Promise.all(names.map((name) => caches.delete(name)));
  }
  window.location.reload();
}

async function setIsLogged(currentRoute: RouteLocationNormalizedLoaded) {
  const user = await securityStore.getUser().catch(() => null);
  if (!currentRoute.meta.requiresAuth) {
    isLogged.value = false;
    return;
  }
  isLogged.value = !!user;
}

if (MOBILE_REGEX.test(navigator.userAgent)) {
  appStore.showMobile();
}

watch(() => route.fullPath, () => setIsLogged(route), { immediate: true });

onMounted(() => {
  void getAppVersion();
  versionIntervalId = setInterval(() => { void getAppVersion(); }, VERSION_CHECK_INTERVAL_MS);
  document.addEventListener('visibilitychange', onVisibilityChange);
});

onUnmounted(() => {
  document.removeEventListener('visibilitychange', onVisibilityChange);
  if (versionIntervalId !== null) {
    clearInterval(versionIntervalId);
  }
});
</script>

<style lang="scss">
@import "@/assets/scss/variables";
@import "@/assets/scss/fonts";
@import "@/assets/scss/master";

.no-menu {
  display: none;
}

/* Neutral chrome for standalone non-landing pages (worker registration,
   worker apply, email preferences, 404, unauthorized). Replaces the old
   legacy marketing Header/Footer so those can be removed. Light background,
   slim brand bar that links home. */
.web-layout__bar {
  display: flex;
  align-items: center;
  height: 64px;
  padding: 0 24px;
  background: #fff;
  border-bottom: 1px solid #eee;
}

.web-layout__brand {
  display: inline-flex;
  line-height: 0;
}

.web-layout__brand img {
  height: 32px;
  width: auto;
}

.web-layout__content {
  position: relative;
  min-height: calc(100vh - 64px);
}

/* Landing layout — clip any horizontal overflow from decorative absolute
   elements (glows, blurs, photos, circles) so the page never shows a
   horizontal scrollbar. `clip` is preferred over `hidden` because it does
   NOT create a scroll container (preserves position: sticky behavior). */
.landing-page {
  overflow-x: clip;
  position: relative;
}

.logged-layout {
  display: flex;
  align-items: flex-start;
  position: fixed;
  inset: 0;
  overflow: hidden;
}

.logged-content {
  flex: 1 1 auto;
  min-width: 0;
  height: 100vh;
  overflow-y: auto;
  padding: 16px 32px 24px;
}

/* Legacy .message-version banner removed — replaced by AppVersionToast
   (src/components/landing/shared/layout/AppVersionToast.vue) which renders
   non-invasively in the bottom-right corner. */

@include compact-desktop {
  .logged-content {
    padding: 16px 16px 20px;
  }
}

@media (max-width: 1023px) {
  .logged-layout,
  .logged-content {
    position: static;
    height: auto;
    overflow: visible;
  }

  /* The sidebar is an off-canvas drawer here, so it no longer reserves
     inline space; the fixed top bar does the reserving instead. */
  .logged-content {
    padding: 72px 16px 24px;
  }
}
</style>
