import React, { useState } from 'react';
import { Navigate, NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom';
import { useAuth } from '../../context/AuthContext';
import Sidebar from './Sidebar';
import Navbar from './Navbar';
import { COMPANY_META } from '../../lib/companies';
import { workspaceSections, pageTitle, workspaceActive, contextualLinks } from '../../lib/navigation';
import { ArrowLeftRight, Menu, X } from 'lucide-react';

const PrivateLayout: React.FC = () => {
  const { isAuthenticated, isMainAdmin, activeCompany, loading, user, logout } = useAuth();
  const [menuOpen, setMenuOpen] = useState(false);
  const location = useLocation();
  const navigate = useNavigate();

  if (loading) {
    return (
      <div className="h-screen w-screen flex items-center justify-center bg-background text-foreground font-sans">
        <div className="flex flex-col items-center space-y-4">
          <div className="animate-spin rounded-full h-10 w-10 border-t-2 border-b-2 border-primary"></div>
          <p className="text-sm font-medium text-muted-foreground">Loading workspace...</p>
        </div>
      </div>
    );
  }

  if (!isAuthenticated) {
    return <Navigate to="/login" replace />;
  }

  if (isMainAdmin && !activeCompany) {
    return <Navigate to="/select-company" replace />;
  }

  return (
    <div className="flex h-screen overflow-hidden bg-background">
      <Sidebar />
      <div className="flex-1 min-w-0 flex flex-col overflow-hidden">
        <Navbar />
        <div className="md:hidden shrink-0 border-b border-border bg-card">
          <button className="flex w-full items-center justify-between px-4 py-3 text-sm" aria-label="Workspace menu" aria-controls="mobile-workspace-navigation" aria-expanded={menuOpen} onClick={() => setMenuOpen(!menuOpen)}>
            <span>{pageTitle(location.pathname)}{activeCompany ? ` · ${COMPANY_META[activeCompany].short}` : ''}</span>{menuOpen ? <X size={20} /> : <Menu size={20} />}
          </button>
          {menuOpen && <nav id="mobile-workspace-navigation" aria-label="Mobile navigation" className="max-h-[60vh] space-y-4 overflow-y-auto px-4 pb-4">
            {isMainAdmin && (
              <button
                type="button"
                onClick={() => { setMenuOpen(false); navigate('/select-company'); }}
                className="flex w-full items-center justify-between rounded-lg border border-border bg-secondary/50 px-3 py-2 text-xs font-semibold text-foreground"
              >
                <span>Switch company</span>
                <ArrowLeftRight size={14} />
              </button>
            )}
            {workspaceSections.filter(s => !s.adminOnly || user?.role === 'Admin').map(section => <section key={section.label}>
              <h2 className="mb-2 text-xs font-bold uppercase tracking-wider text-muted-foreground">{section.label}</h2>
              <div className="grid grid-cols-2 gap-2">{section.links.map(link => <NavLink key={link.to} to={link.to} onClick={() => setMenuOpen(false)} className={() => `flex min-h-11 items-center gap-2 rounded-lg p-2 text-sm ${workspaceActive(link.to, location.pathname) ? 'bg-primary text-primary-foreground font-semibold' : 'bg-secondary/40 text-muted-foreground'}`}><link.icon size={16} className="shrink-0" />{link.label}</NavLink>)}</div>
            </section>)}<button onClick={logout} className="min-h-11 text-sm text-muted-foreground">Sign out</button>
          </nav>}
        </div>
        <main className="flex-1 overflow-y-auto bg-background/50 p-4 md:p-8">
          {contextualLinks(location.pathname).length > 0 && <nav aria-label="Section options" className="flex flex-wrap gap-2 mb-6">{contextualLinks(location.pathname).map(link => <NavLink key={link.to} to={link.to} className={({ isActive }) => `rounded-lg px-4 py-2 text-sm font-medium border ${isActive ? 'border-primary bg-primary text-primary-foreground' : 'border-border bg-card text-muted-foreground hover:text-foreground'}`}>{link.label}</NavLink>)}</nav>}
          <Outlet />
        </main>
      </div>
    </div>
  );
};

export default PrivateLayout;
