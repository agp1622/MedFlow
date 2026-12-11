import axios from 'axios'
import toast from 'react-hot-toast'
import i18n, { currentLanguage } from '@/i18n'

const api = axios.create({
  baseURL: '/api',
  headers: { 'Content-Type': 'application/json' },
})

// Attach JWT on every request
api.interceptors.request.use((config) => {
  const token = localStorage.getItem('medflow_token')
  if (token) config.headers.Authorization = `Bearer ${token}`
  // The API localizes its user-facing messages from this header
  config.headers['Accept-Language'] = currentLanguage()
  return config
})

// One refresh at a time: requests that fail together wait for the same new token
let refreshing: Promise<boolean> | null = null
function refreshSession(): Promise<boolean> {
  refreshing ??= (async () => {
    const refreshToken = localStorage.getItem('medflow_refresh')
    if (!refreshToken) return false
    try {
      // Plain axios on purpose: this call must not go through the interceptors below
      const { data } = await axios.post('/api/auth/refresh', { refreshToken })
      localStorage.setItem('medflow_token', data.token)
      localStorage.setItem('medflow_refresh', data.refreshToken)
      return true
    } catch {
      return false
    } finally {
      refreshing = null
    }
  })()
  return refreshing
}

// Expired access token: renew it once and repeat the request; if that fails the session is over
api.interceptors.response.use(
  (res) => res,
  async (err) => {
    // A 401 from the auth endpoints means bad credentials, not an expired session: let the caller show its message
    const isAuthCall = String(err.config?.url ?? '').startsWith('/auth/')
    if (err.response?.status === 401 && !isAuthCall) {
      if (!err.config._retried && await refreshSession()) {
        err.config._retried = true
        return api(err.config)
      }
      localStorage.removeItem('medflow_token')
      localStorage.removeItem('medflow_refresh')
      localStorage.removeItem('medflow_user')
      window.location.href = '/login'
    } else if (err.response?.status === 403 && err.response?.data?.code === 'two_factor_required') {
      // The clinic requires two-step verification and this account has not set it up: only Security is usable
      if (!window.location.pathname.startsWith('/security')) window.location.href = '/security?required=1'
    } else if (err.response?.status >= 500) {
      toast.error(i18n.t('errors.server'))
    }
    return Promise.reject(err)
  }
)

export default api
