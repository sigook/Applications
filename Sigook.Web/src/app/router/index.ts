import { createRouter, createWebHistory, RouteRecordRaw, RouteLocationNormalized } from "vue-router";
import NotFound from "@/app/pages/NotFound.vue";
import SilentRefresh from "@/app/pages/SilentRefresh.vue";
import Unauthorized from "@/app/pages/Unauthorized.vue";
import EmailPreferences from "@/app/pages/EmailPreferences.vue";
import Callback from "@/app/pages/Callback.vue";
import routesCompany from "@/modules/company/routes";
import routesAgency from "@/modules/agency/routes";
import routesWorker from "@/modules/worker/routes";
import routesLanding from "@/modules/landing/routes";
import pinia from "@/app/stores";
import { useSecurityStore } from "@/app/stores/security";

const Login = () => import("@/app/pages/auth/Login.vue");
const ForgotPassword = () => import("@/app/pages/auth/ForgotPassword.vue");
const ConfirmEmail = () => import("@/app/pages/auth/ConfirmEmail.vue");
const CreatePassword = () => import("@/app/pages/auth/CreatePassword.vue");

const routes: RouteRecordRaw[] = [
  {
    path: "/callback",
    name: 'callback',
    component: Callback
  },
  {
    path: "/login",
    name: "login",
    component: Login,
    meta: {
      layout: "auth",
    },
  },
  {
    path: "/forgot-password",
    name: "forgot-password",
    component: ForgotPassword,
    meta: {
      layout: "auth",
    },
  },
  {
    path: "/confirm-email",
    name: "confirm-email",
    component: ConfirmEmail,
    meta: {
      layout: "auth",
    },
  },
  {
    path: "/create-password",
    name: "create-password",
    component: CreatePassword,
    meta: {
      layout: "auth",
    },
  },
  {
    path: "/silent-refresh",
    name: "silent-refresh",
    component: SilentRefresh,
  },
  {
    path: "/unauthorized",
    name: "unauthorized",
    component: Unauthorized,
  },
  {
    path: "/:pathMatch(.*)*",
    name: "not-found",
    component: NotFound,
  },
  {
    path: "/email-preferences",
    component: EmailPreferences,
    meta: {
      requiresAuth: false,
      layout: "web",
    },
  },
];
const router = createRouter({
  history: createWebHistory(),
  scrollBehavior(to) {
    if (to.hash) {
      return { el: to.hash, top: 90, behavior: 'smooth' };
    }
    return false;
  },
  routes: routes
    .concat(routesAgency)
    .concat(routesCompany)
    .concat(routesWorker)
    .concat(routesLanding),
});
router.beforeEach(async (to, from, next) => {
  if (from.name !== 'open-positions' && !to.hash) {
    setTimeout(() => {
      window.scrollTo(0, 0);
    }, 0);
  }
  if (to.meta.requiresAuth) {
    const securityStore = useSecurityStore(pinia);
    const user = await securityStore.getUser();
    if (!user) {
      next({ path: "/login", query: { returnUrl: to.fullPath } });
    } else if (!isAllowed(to, securityStore.userRoles)) {
      next("/unauthorized");
    } else {
      next();
    }
  } else {
    if (to.meta.resolveUser) {
      await useSecurityStore(pinia).getUser().catch(() => null);
    }
    next();
  }
});

function isAllowed(to: RouteLocationNormalized, userRoles: string[]): boolean {
  const allowedRoles = to.meta.role as string[] | undefined;
  if (!allowedRoles?.length) return true;
  return userRoles.some((ur) => allowedRoles.includes(ur));
}

const CANONICAL_ORIGIN = "https://www.sigook.com";

function setCanonical(path: string): void {
  const url = `${CANONICAL_ORIGIN}${path}`;
  let link = document.querySelector<HTMLLinkElement>('link[rel="canonical"]');
  if (!link) {
    link = document.createElement("link");
    link.rel = "canonical";
    document.head.appendChild(link);
  }
  link.href = url;
  let ogUrl = document.querySelector<HTMLMetaElement>('meta[property="og:url"]');
  if (!ogUrl) {
    ogUrl = document.createElement("meta");
    ogUrl.setAttribute("property", "og:url");
    document.head.appendChild(ogUrl);
  }
  ogUrl.setAttribute("content", url);
}

function removeCanonical(): void {
  document.querySelector('link[rel="canonical"]')?.remove();
  document.querySelector('meta[property="og:url"]')?.remove();
}

const SITE_NAME = "Sigook";
const DEFAULT_TITLE = "Sigook® - Connecting Talent with Opportunity";
const DEFAULT_DESCRIPTION =
  "Sigook connects job seekers with top employers across the United States. Find temporary, contract, and permanent jobs in skilled trades, industrial, and professional sectors.";

function setMetaContent(selector: string, value: string): void {
  const el = document.querySelector<HTMLMetaElement>(selector);
  if (el) el.setAttribute("content", value);
}

function setPageMeta(to: RouteLocationNormalized): void {
  const isLanding = to.meta.layout === "landing";
  const pageTitle = to.meta.title as string | undefined;
  const pageDescription = to.meta.description as string | undefined;
  const title = isLanding && pageTitle ? `${pageTitle} | ${SITE_NAME}` : DEFAULT_TITLE;
  const description = (isLanding && pageDescription) || DEFAULT_DESCRIPTION;

  const indexable = isLanding && !to.meta.noindex;

  document.title = title;
  setMetaContent('meta[name="robots"]', indexable ? "index, follow" : "noindex, follow");
  setMetaContent('meta[name="description"]', description);
  setMetaContent('meta[property="og:title"]', title);
  setMetaContent('meta[property="og:description"]', description);
  setMetaContent('meta[name="twitter:title"]', title);
  setMetaContent('meta[name="twitter:description"]', description);
}

router.afterEach((to) => {
  setPageMeta(to);
  if (to.name === "not-found") {
    removeCanonical();
    return;
  }
  setCanonical(to.path);
});

export default router;
