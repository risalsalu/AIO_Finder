import React, { createContext, useContext, useState, useEffect, useCallback } from 'react';
import api from '../lib/axios';
import { useQueryClient } from '@tanstack/react-query';

export type CompanySlug = 'neoriz' | 'emblingo';

interface User {
  id: string;
  email: string;
  firstName: string;
  lastName: string;
  role: string;
  companySlug?: CompanySlug | null;
}

interface AuthContextType {
  user: User | null;
  loading: boolean;
  isAuthenticated: boolean;
  isMainAdmin: boolean;
  activeCompany: CompanySlug | null;
  selectCompany: (slug: CompanySlug) => void;
  clearCompany: () => void;
  theme: 'dark' | 'light';
  toggleTheme: () => void;
  login: (email: string, password: string) => Promise<{ isMainAdmin: boolean }>;
  logout: () => void;
}

const AuthContext = createContext<AuthContextType | undefined>(undefined);

function normalizeCompany(value?: string | null): CompanySlug | null {
  if (value === 'neoriz' || value === 'emblingo') return value;
  return null;
}

export const AuthProvider: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const queryClient = useQueryClient();
  const [user, setUser] = useState<User | null>(null);
  const [activeCompany, setActiveCompany] = useState<CompanySlug | null>(() =>
    normalizeCompany(localStorage.getItem('activeCompany'))
  );
  const [loading, setLoading] = useState(true);
  const [theme, setTheme] = useState<'dark' | 'light'>(() => {
    const saved = localStorage.getItem('theme');
    if (saved === 'light' || saved === 'dark') return saved;
    return 'light';
  });

  const isMainAdmin = user?.role === 'Admin' && !normalizeCompany(user?.companySlug);

  const selectCompany = useCallback((slug: CompanySlug) => {
    localStorage.setItem('activeCompany', slug);
    setActiveCompany(slug);
    queryClient.clear();
  }, [queryClient]);

  const clearCompany = useCallback(() => {
    localStorage.removeItem('activeCompany');
    setActiveCompany(null);
    queryClient.clear();
  }, [queryClient]);

  const logout = useCallback(() => {
    const refreshToken = localStorage.getItem('refreshToken');
    const accessToken = localStorage.getItem('accessToken');
    if (refreshToken && accessToken) {
      api.post('/api/auth/revoke', JSON.stringify(refreshToken), {
        headers: { Authorization: `Bearer ${accessToken}` },
      }).catch(() => {});
    }
    localStorage.removeItem('accessToken');
    localStorage.removeItem('refreshToken');
    localStorage.removeItem('user');
    localStorage.removeItem('activeCompany');
    setUser(null);
    setActiveCompany(null);
    queryClient.clear();
  }, [queryClient]);

  useEffect(() => {
    const root = window.document.documentElement;
    if (theme === 'dark') {
      root.classList.add('dark');
    } else {
      root.classList.remove('dark');
    }
    localStorage.setItem('theme', theme);
  }, [theme]);

  useEffect(() => {
    const initAuth = async () => {
      const token = localStorage.getItem('accessToken');
      const savedUser = localStorage.getItem('user');

      if (token && savedUser) {
        try {
          const parsed: User = JSON.parse(savedUser);
          setUser(parsed);
          const locked = normalizeCompany(parsed.companySlug);
          if (locked) {
            localStorage.setItem('activeCompany', locked);
            setActiveCompany(locked);
          }

          const res = await api.get('/api/auth/me');
          if (res.status === 200) {
            const profile: User = res.data;
            setUser(profile);
            localStorage.setItem('user', JSON.stringify(profile));
            const profileCompany = normalizeCompany(profile.companySlug);
            if (profileCompany) {
              localStorage.setItem('activeCompany', profileCompany);
              setActiveCompany(profileCompany);
            }
          }
        } catch {
          logout();
        }
      }
      setLoading(false);
    };
    initAuth();
  }, [logout]);

  const login = async (email: string, password: string) => {
    const res = await api.post('/api/auth/login', { email, password });
    const { accessToken, refreshToken, ...userData } = res.data;

    localStorage.setItem('accessToken', accessToken);
    localStorage.setItem('refreshToken', refreshToken);
    localStorage.setItem('user', JSON.stringify(userData));
    setUser(userData);

    const lockedCompany = normalizeCompany(userData.companySlug);
    const mainAdmin = userData.role === 'Admin' && !lockedCompany;
    if (lockedCompany) {
      localStorage.setItem('activeCompany', lockedCompany);
      setActiveCompany(lockedCompany);
    } else {
      localStorage.removeItem('activeCompany');
      setActiveCompany(null);
    }
    queryClient.clear();
    return { isMainAdmin: mainAdmin };
  };

  const toggleTheme = () => {
    setTheme((prev) => (prev === 'dark' ? 'light' : 'dark'));
  };

  return (
    <AuthContext.Provider
      value={{
        user,
        loading,
        isAuthenticated: !!user,
        isMainAdmin,
        activeCompany,
        selectCompany,
        clearCompany,
        theme,
        toggleTheme,
        login,
        logout,
      }}
    >
      {children}
    </AuthContext.Provider>
  );
};

// eslint-disable-next-line react-refresh/only-export-components
export const useAuth = () => {
  const context = useContext(AuthContext);
  if (!context) {
    throw new Error('useAuth must be used within an AuthProvider');
  }
  return context;
};
