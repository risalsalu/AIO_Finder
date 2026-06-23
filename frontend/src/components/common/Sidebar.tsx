import React from 'react';
import { NavLink } from 'react-router-dom';
import { useAuth } from '../../context/AuthContext';
import { 
  LayoutDashboard, 
  Map, 
  Layers, 
  LogOut, 
  Moon, 
  Sun,
  ShieldCheck,
  User
} from 'lucide-react';

const Sidebar: React.FC = () => {
  const { user, logout, theme, toggleTheme } = useAuth();

  const links = [
    { to: '/dashboard', label: 'Dashboard', icon: LayoutDashboard },
    { to: '/search', label: 'Nearby Search', icon: Map },
    { to: '/crm', label: 'CRM Pipeline', icon: Layers },
  ];

  // If user is Admin, show Admin Center
  if (user?.role === 'Admin') {
    links.push({ to: '/admin', label: 'Admin Center', icon: ShieldCheck });
  }

  return (
    <aside className="w-64 bg-card text-card-foreground border-r border-border flex flex-col justify-between h-screen sticky top-0 font-sans shadow-md">
      <div>
        {/* Logo */}
        <div className="p-6 border-b border-border flex items-center space-x-2">
          <div className="bg-primary text-primary-foreground p-2 rounded-xl shadow-lg shadow-primary/30">
            <LayoutDashboard className="h-6 w-6 animate-pulse-slow" />
          </div>
          <span className="text-xl font-bold tracking-tight bg-gradient-to-r from-primary to-indigo-500 bg-clip-text text-transparent">
            Local Lead AI
          </span>
        </div>

        {/* Navigation Links */}
        <nav className="p-4 space-y-1">
          {links.map((link) => {
            const Icon = link.icon;
            return (
              <NavLink
                key={link.to}
                to={link.to}
                className={({ isActive }) =>
                  `flex items-center space-x-3 px-4 py-3 rounded-xl transition-all duration-200 group font-medium ${
                    isActive
                      ? 'bg-primary text-primary-foreground shadow-md shadow-primary/20 scale-[1.02]'
                      : 'hover:bg-secondary text-muted-foreground hover:text-foreground'
                  }`
                }
              >
                <Icon className="h-5 w-5 transition-transform duration-200 group-hover:scale-110" />
                <span>{link.label}</span>
              </NavLink>
            );
          })}
        </nav>
      </div>

      {/* User Actions & Toggle Theme */}
      <div className="p-4 border-t border-border space-y-4">
        {/* Theme toggle */}
        <button
          onClick={toggleTheme}
          className="w-full flex items-center justify-between px-4 py-3 rounded-xl hover:bg-secondary text-muted-foreground hover:text-foreground transition-all duration-200"
        >
          <div className="flex items-center space-x-3">
            {theme === 'dark' ? (
              <>
                <Moon className="h-5 w-5 text-indigo-400" />
                <span>Dark Mode</span>
              </>
            ) : (
              <>
                <Sun className="h-5 w-5 text-amber-500" />
                <span>Light Mode</span>
              </>
            )}
          </div>
          <div className="w-8 h-4 bg-border rounded-full relative flex items-center px-0.5">
            <div
              className={`w-3.5 h-3.5 bg-primary-foreground rounded-full shadow transition-all duration-200 ${
                theme === 'dark' ? 'translate-x-3.5 bg-primary' : 'translate-x-0'
              }`}
            />
          </div>
        </button>

        {/* User Card */}
        <div className="flex items-center space-x-3 px-2">
          <div className="h-10 w-10 bg-primary/10 border border-primary/20 rounded-full flex items-center justify-center text-primary font-bold text-lg">
            {user?.firstName?.[0] || <User className="h-5 w-5" />}
          </div>
          <div className="flex-1 min-w-0">
            <p className="text-sm font-semibold truncate leading-tight text-foreground">
              {user?.firstName} {user?.lastName}
            </p>
            <p className="text-xs text-muted-foreground truncate">{user?.role}</p>
          </div>
        </div>

        {/* Logout */}
        <button
          onClick={logout}
          className="w-full flex items-center space-x-3 px-4 py-3 rounded-xl text-destructive hover:bg-destructive/10 transition-all duration-200 font-medium group"
        >
          <LogOut className="h-5 w-5 transition-transform duration-200 group-hover:translate-x-0.5" />
          <span>Logout</span>
        </button>
      </div>
    </aside>
  );
};

export default Sidebar;
