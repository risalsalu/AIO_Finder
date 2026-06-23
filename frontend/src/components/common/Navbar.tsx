import React from 'react';
import { useLocation } from 'react-router-dom';

const Navbar: React.FC = () => {
  const location = useLocation();

  const getPageTitle = () => {
    switch (location.pathname) {
      case '/dashboard':
        return 'Overview & Analytics';
      case '/search':
        return 'Lead Discovery Search';
      case '/crm':
        return 'CRM Lead Board';
      case '/admin':
        return 'Admin Center & System Logs';
      default:
        return 'Local Lead AI';
    }
  };

  return (
    <header className="h-16 border-b border-border bg-card/50 backdrop-blur-md flex items-center justify-between px-8 sticky top-0 z-40">
      <div className="flex items-center space-x-3">
        <h1 className="text-xl font-bold tracking-tight text-foreground font-sans">
          {getPageTitle()}
        </h1>
      </div>
      
      <div className="flex items-center space-x-4">
        <span className="text-xs font-semibold bg-primary/10 border border-primary/20 text-primary px-3 py-1 rounded-full">
          Production V1.0
        </span>
      </div>
    </header>
  );
};

export default Navbar;
