import React from 'react';
import { NavLink, useNavigate, useLocation } from 'react-router-dom';
import { useAuth } from '../../context/AuthContext';
import { workspaceSections, workspaceActive } from '../../lib/navigation';
import BrandLogo from './BrandLogo';
import {
  ArrowLeftRight,
  LogOut,
  Moon,
  Sun,
  User,
} from 'lucide-react';

const Sidebar: React.FC = () => {
  const { user, isMainAdmin, activeCompany, logout, theme, toggleTheme } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();

  return (
    <aside className="hidden md:flex shrink-0 w-64 bg-card text-card-foreground border-r border-border flex-col justify-between h-screen sticky top-0 font-sans">
      <div className="flex min-h-0 flex-1 flex-col">
        {/* Brand Header */}
        <div className="p-5 border-b border-border space-y-3">
          <BrandLogo company={activeCompany} />
          {isMainAdmin && (
            <button
              type="button"
              onClick={() => navigate('/select-company')}
              className="w-full flex items-center justify-between px-3 py-2 rounded-lg border border-border bg-secondary/50 hover:bg-secondary text-xs font-semibold text-foreground transition"
            >
              <span>Switch company</span>
              <ArrowLeftRight className="h-3.5 w-3.5 text-muted-foreground" />
            </button>
          )}
        </div>

        {/* Navigation Links */}
        <nav aria-label="Workspace navigation" className="min-h-0 flex-1 overflow-y-auto p-3 space-y-5">
          {workspaceSections.filter(section => !section.adminOnly || user?.role === 'Admin').map(section => <section key={section.label}>
            <h2 className="px-4 pb-2 text-[10px] font-bold uppercase tracking-widest text-muted-foreground">{section.label}</h2>
          {section.links.map((link) => {
            const Icon = link.icon;
            return (
              <NavLink
                key={link.to}
                to={link.to}
                className={() =>
                  `flex items-center space-x-3 px-4 py-2.5 rounded-lg transition-colors duration-150 group text-sm font-medium ${
                    workspaceActive(link.to, location.pathname)
                      ? 'bg-primary text-primary-foreground shadow-sm'
                      : 'hover:bg-secondary text-muted-foreground hover:text-foreground'
                  }`
                }
              >
                <Icon className="h-4 w-4 shrink-0" />
                <span>{link.label}</span>
              </NavLink>
            );
          })}</section>)}
        </nav>
      </div>

      {/* User Actions & Toggle Theme */}
      <div className="p-4 border-t border-border space-y-3">
        <button
          onClick={toggleTheme}
          className="w-full flex items-center justify-between px-3 py-2.5 rounded-lg hover:bg-secondary text-sm text-muted-foreground hover:text-foreground transition-colors"
        >
          <div className="flex items-center space-x-2.5">
            {theme === 'dark' ? (
              <>
                <Moon className="h-4 w-4" />
                <span>Dark Mode</span>
              </>
            ) : (
              <>
                <Sun className="h-4 w-4" />
                <span>Light Mode</span>
              </>
            )}
          </div>
          <div className="w-8 h-4 bg-border rounded-full relative flex items-center px-0.5">
            <div
              className={`w-3.5 h-3.5 bg-primary rounded-full shadow transition-transform duration-200 ${
                theme === 'dark' ? 'translate-x-3.5' : 'translate-x-0'
              }`}
            />
          </div>
        </button>

        <div className="flex items-center space-x-3 px-2">
          <div className="h-9 w-9 bg-primary/10 border border-primary/20 rounded-full flex items-center justify-center text-primary font-bold text-sm">
            {user?.firstName?.[0] || <User className="h-4 w-4" />}
          </div>
          <div className="flex-1 min-w-0">
            <p className="text-sm font-semibold truncate leading-tight text-foreground">
              {user?.firstName} {user?.lastName}
            </p>
            <p className="text-xs text-muted-foreground truncate">{user?.role}</p>
          </div>
        </div>

        <button
          onClick={logout}
          className="w-full flex items-center space-x-2.5 px-3 py-2.5 rounded-lg text-sm text-destructive hover:bg-destructive/10 transition-colors font-medium"
        >
          <LogOut className="h-4 w-4" />
          <span>Logout</span>
        </button>
      </div>
    </aside>
  );
};

export default Sidebar;
