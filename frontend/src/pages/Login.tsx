import React, { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { useAuth } from '../context/AuthContext';
import axios from 'axios';
import { Mail, Lock, AlertCircle, Sun, Moon, Building2, MapPin, CheckCircle2 } from 'lucide-react';
import BrandLogo from '../components/common/BrandLogo';

const Login: React.FC = () => {
  const { login, theme, toggleTheme } = useAuth();
  const navigate = useNavigate();

  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!email || !password) {
      setError('Please enter your email and password.');
      return;
    }

    setLoading(true);
    setError(null);
    try {
      const { isMainAdmin } = await login(email, password);
      navigate(isMainAdmin ? '/select-company' : '/dashboard');
    } catch (err) {
      const message = axios.isAxiosError(err)
        ? err.response?.data?.message
        : null;
      setError(message || 'Invalid email or password.');
    } finally {
      setLoading(false);
    }
  };

  return (
    <div className="min-h-screen bg-background text-foreground flex flex-col lg:flex-row font-sans">
      {/* Left Editorial Visual Showcase (Instagram / LinkedIn style) */}
      <div className="hidden lg:flex lg:w-[54%] bg-secondary/40 border-r border-border p-10 xl:p-14 flex-col justify-between">
        <div className="flex items-center justify-between">
          <BrandLogo />
          <div className="flex items-center gap-2 text-xs font-semibold text-muted-foreground">
            <span className="rounded-full border border-border bg-card px-3 py-1">Neoriz Solutions</span>
            <span className="rounded-full border border-border bg-card px-3 py-1">Emblingo Technologies</span>
          </div>
        </div>

        <div className="my-auto py-8 space-y-6 max-w-2xl">
          <div className="space-y-3">
            <h1 className="text-3xl xl:text-4xl font-bold tracking-tight text-foreground leading-tight">
              Local business discovery and sales pipelines, organized by company.
            </h1>
            <p className="text-sm text-muted-foreground leading-relaxed max-w-xl">
              Discover local businesses, run technical website audits, and manage your outreach pipeline in dedicated workspaces for Neoriz Solutions and Emblingo Technologies.
            </p>
          </div>

          {/* Photo Collage Grid */}
          <div className="grid grid-cols-12 gap-4 items-stretch">
            <div className="col-span-7 rounded-2xl overflow-hidden border border-border bg-card shadow-sm">
              <img
                src="/images/login-workspace.jpg"
                alt="Sales team collaborating in a bright office"
                className="w-full h-64 object-cover"
              />
              <div className="p-4 flex items-center justify-between text-xs">
                <span className="font-semibold text-foreground flex items-center gap-1.5">
                  <Building2 className="h-4 w-4 text-primary" />
                  Dedicated Company Workspaces
                </span>
                <span className="text-muted-foreground">Isolated CRM</span>
              </div>
            </div>

            <div className="col-span-5 flex flex-col gap-4">
              <div className="rounded-2xl overflow-hidden border border-border bg-card shadow-sm flex-1 flex flex-col">
                <img
                  src="/images/login-showcase.jpg"
                  alt="Local retail storefront and cafe"
                  className="w-full h-40 object-cover"
                />
                <div className="p-3.5 text-xs space-y-1">
                  <p className="font-semibold text-foreground flex items-center gap-1.5">
                    <MapPin className="h-3.5 w-3.5 text-primary" />
                    Local Market Discovery
                  </p>
                  <p className="text-muted-foreground">Map search, audits & follow-ups</p>
                </div>
              </div>

              <div className="rounded-2xl border border-border bg-card p-4 text-xs space-y-1.5 shadow-sm">
                <div className="flex items-center gap-1.5 font-semibold text-foreground">
                  <CheckCircle2 className="h-4 w-4 text-primary" />
                  <span>Private Team Access</span>
                </div>
                <p className="text-muted-foreground">
                  Authorized team accounts only. Sign in to open your company CRM.
                </p>
              </div>
            </div>
          </div>
        </div>

        <p className="text-xs text-muted-foreground">
          © {new Date().getFullYear()} Neoriz Solutions & Emblingo Technologies · Internal Sales Platform
        </p>
      </div>

      {/* Right Sign-In Column */}
      <div className="flex-1 flex flex-col justify-between p-6 sm:p-10">
        <div className="flex items-center justify-between">
          <div className="lg:hidden">
            <BrandLogo />
          </div>
          <div className="ml-auto">
            <button
              type="button"
              onClick={toggleTheme}
              className="inline-flex items-center gap-2 rounded-lg border border-border bg-card px-3 py-2 text-xs font-medium text-foreground hover:bg-secondary transition"
              aria-label="Toggle color theme"
            >
              {theme === 'dark' ? <Sun className="h-4 w-4" /> : <Moon className="h-4 w-4" />}
              <span>{theme === 'dark' ? 'Light mode' : 'Dark mode'}</span>
            </button>
          </div>
        </div>

        <div className="my-auto mx-auto w-full max-w-md space-y-6">
          {/* Mobile compact photo banner */}
          <div className="lg:hidden rounded-2xl overflow-hidden border border-border bg-card">
            <img
              src="/images/login-workspace.jpg"
              alt="Team workspace"
              className="w-full h-36 object-cover"
            />
          </div>

          <div className="bg-card text-card-foreground border border-border p-7 sm:p-8 rounded-2xl shadow-sm space-y-6">
            <div className="space-y-1">
              <h2 className="text-2xl font-bold tracking-tight">Sign in</h2>
              <p className="text-sm text-muted-foreground">
                Use your company account or main administrator login.
              </p>
            </div>

            {error && (
              <div className="bg-destructive/10 border border-destructive/20 text-destructive text-sm px-4 py-3 rounded-xl flex items-center space-x-2">
                <AlertCircle className="h-4 w-4 shrink-0" />
                <span>{error}</span>
              </div>
            )}

            <form onSubmit={handleSubmit} className="space-y-4">
              <div className="space-y-1.5">
                <label className="text-sm font-medium text-foreground">Work Email</label>
                <div className="relative">
                  <span className="absolute inset-y-0 left-0 pl-3 flex items-center text-muted-foreground">
                    <Mail className="h-4 w-4" />
                  </span>
                  <input
                    type="email"
                    value={email}
                    onChange={(e) => setEmail(e.target.value)}
                    placeholder="name@company.com"
                    className="w-full pl-9 pr-4 py-2.5 bg-background border border-border rounded-xl focus:outline-none focus:ring-2 focus:ring-primary text-sm text-foreground transition"
                    required
                  />
                </div>
              </div>

              <div className="space-y-1.5">
                <label className="text-sm font-medium text-foreground">Password</label>
                <div className="relative">
                  <span className="absolute inset-y-0 left-0 pl-3 flex items-center text-muted-foreground">
                    <Lock className="h-4 w-4" />
                  </span>
                  <input
                    type="password"
                    value={password}
                    onChange={(e) => setPassword(e.target.value)}
                    placeholder="••••••••"
                    className="w-full pl-9 pr-4 py-2.5 bg-background border border-border rounded-xl focus:outline-none focus:ring-2 focus:ring-primary text-sm text-foreground transition"
                    required
                  />
                </div>
              </div>

              <button
                type="submit"
                disabled={loading}
                className="w-full py-2.5 bg-primary text-primary-foreground font-semibold rounded-xl hover:opacity-95 transition disabled:opacity-50 text-sm"
              >
                {loading ? 'Signing in...' : 'Sign In'}
              </button>
            </form>
          </div>
        </div>

        <p className="text-xs text-center text-muted-foreground lg:hidden">
          Neoriz Solutions & Emblingo Technologies
        </p>
      </div>
    </div>
  );
};

export default Login;
