import React from 'react';
import { Navigate, useNavigate } from 'react-router-dom';
import { Building2, ArrowRight, LogOut, ShieldCheck, Sun, Moon } from 'lucide-react';
import { useAuth, type CompanySlug } from '../context/AuthContext';
import BrandLogo from '../components/common/BrandLogo';

const COMPANIES: {
  slug: CompanySlug;
  name: string;
  domain: string;
  description: string;
  team: string;
}[] = [
  {
    slug: 'neoriz',
    name: 'Neoriz Solutions',
    domain: 'neorizsolutions.com',
    description: 'Isolated CRM pipeline, prospect scoring, discovery runs, and AI assistant for Neoriz Solutions.',
    team: 'neon@neorizsolutions.com · rizal@neorizsolutions.com',
  },
  {
    slug: 'emblingo',
    name: 'Emblingo Technologies',
    domain: 'emblingo.com',
    description: 'Isolated CRM pipeline, prospect scoring, discovery runs, and AI assistant for Emblingo Technologies.',
    team: 'rishal@emblingo.com · mubashir@emblingo.com · rizal@emblingo.com',
  },
];

const CompanySelect: React.FC = () => {
  const { isAuthenticated, isMainAdmin, activeCompany, selectCompany, logout, theme, toggleTheme } = useAuth();
  const navigate = useNavigate();

  if (!isAuthenticated) {
    return <Navigate to="/login" replace />;
  }

  if (!isMainAdmin && activeCompany) {
    return <Navigate to="/dashboard" replace />;
  }

  const handleChoose = (slug: CompanySlug) => {
    selectCompany(slug);
    navigate('/dashboard');
  };

  return (
    <div className="min-h-screen bg-background text-foreground flex flex-col">
      <header className="border-b border-border bg-card px-6 py-4 flex items-center justify-between">
        <BrandLogo />
        <div className="flex items-center gap-3">
          <button
            type="button"
            onClick={toggleTheme}
            className="inline-flex items-center gap-2 rounded-lg border border-border bg-background px-3 py-2 text-xs font-medium text-foreground hover:bg-secondary transition"
          >
            {theme === 'dark' ? <Sun className="h-4 w-4" /> : <Moon className="h-4 w-4" />}
            <span>{theme === 'dark' ? 'Light' : 'Dark'}</span>
          </button>
          <button
            type="button"
            onClick={logout}
            className="inline-flex items-center gap-2 rounded-lg border border-border px-3 py-2 text-xs font-medium text-destructive hover:bg-destructive/10 transition"
          >
            <LogOut className="h-4 w-4" />
            <span>Sign out</span>
          </button>
        </div>
      </header>

      <main className="flex-1 flex items-center justify-center px-4 py-12">
        <div className="w-full max-w-4xl space-y-8">
          <div className="space-y-2">
            <div className="inline-flex items-center gap-2 rounded-full border border-border bg-card px-3 py-1 text-xs font-semibold text-primary">
              <ShieldCheck className="h-3.5 w-3.5" />
              <span>Main Administrator Access</span>
            </div>
            <h1 className="text-3xl font-bold tracking-tight">Select a company workspace</h1>
            <p className="text-sm text-muted-foreground max-w-2xl">
              Each company has its own isolated leads, search history, prospects, and pipeline. Choose which workspace to manage.
            </p>
          </div>

          <div className="grid gap-6 md:grid-cols-2">
            {COMPANIES.map((company) => {
              const isCurrent = activeCompany === company.slug;
              return (
                <button
                  key={company.slug}
                  type="button"
                  onClick={() => handleChoose(company.slug)}
                  className={`group text-left rounded-2xl border bg-card p-7 shadow-sm transition hover:border-primary hover:shadow-md flex flex-col justify-between gap-6 ${
                    isCurrent ? 'border-primary ring-2 ring-primary/20' : 'border-border'
                  }`}
                >
                  <div className="space-y-4">
                    <div className="flex items-center justify-between">
                      <div className="h-12 w-12 rounded-xl bg-primary/10 text-primary flex items-center justify-center">
                        <Building2 className="h-6 w-6" />
                      </div>
                      {isCurrent && (
                        <span className="rounded-full bg-primary/10 px-3 py-1 text-xs font-semibold text-primary">
                          Active
                        </span>
                      )}
                    </div>
                    <div>
                      <h2 className="text-xl font-bold tracking-tight text-foreground">{company.name}</h2>
                      <p className="text-xs font-medium text-muted-foreground mt-0.5">{company.domain}</p>
                    </div>
                    <p className="text-sm text-muted-foreground leading-relaxed">{company.description}</p>
                  </div>

                  <div className="space-y-4 border-t border-border pt-4">
                    <p className="text-xs text-muted-foreground truncate">Team: {company.team}</p>
                    <div className="inline-flex items-center gap-2 text-sm font-semibold text-primary group-hover:translate-x-0.5 transition-transform">
                      <span>Open {company.name}</span>
                      <ArrowRight className="h-4 w-4" />
                    </div>
                  </div>
                </button>
              );
            })}
          </div>
        </div>
      </main>
    </div>
  );
};

export default CompanySelect;
