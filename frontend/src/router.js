import { createRouter, createWebHistory } from 'vue-router'
import Login from './pages/Login.vue'
import RequestList from './pages/RequestList.vue'
import RequestNew from './pages/RequestNew.vue'
import Atms from './pages/Atms.vue'
import Engineers from './pages/Engineers.vue'
import Profile from './pages/Profile.vue'
import { getCurrentUser, isAuthenticated } from './services/api.js'

export const router = createRouter({
  history: createWebHistory(),
  routes: [
    { path: '/login', name: 'login', component: Login, meta: { guest: true } },
    { path: '/', name: 'dashboard', component: Atms, meta: { auth: true } },
    { path: '/requests', name: 'requests', component: RequestList, meta: { auth: true } },
    { path: '/atms', redirect: '/' },
    { path: '/new', name: 'request-new', component: RequestNew, meta: { auth: true, roles: ['Admin'] } },
    { path: '/engineers', name: 'engineers', component: Engineers, meta: { auth: true, roles: ['Admin'] } },
    { path: '/profile', name: 'profile', component: Profile, meta: { auth: true, roles: ['Engineer'] } },
    // Карта и расчёт маршрутов объединены со страницей заявок.
    { path: '/map', redirect: '/requests' },
    { path: '/:pathMatch(.*)*', redirect: '/' }
  ]
})

router.beforeEach(to => {
  const authenticated = isAuthenticated()
  const user = getCurrentUser()
  if (to.meta.auth && !authenticated) return { name: 'login', query: { redirect: to.fullPath } }
  if (to.meta.guest && authenticated) return '/'
  if (to.meta.roles && !to.meta.roles.includes(user?.role)) return '/'
  return true
})
