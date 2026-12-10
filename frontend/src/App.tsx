import React from 'react';
import { BrowserRouter as Router, Routes, Route, Navigate } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { AuthProvider, useAuth } from './context/AuthContext';
import PrivateLayout from './components/common/PrivateLayout';
import Login from './pages/Login';
import Register from './pages/Register';
import ForgotPassword from './pages/ForgotPassword';
import ResetPassword from './pages/ResetPassword';
import Dashboard from './pages/Dashboard';
import Search from './pages/Search';
import Crm from './pages/Crm';
import Prospects from './pages/Prospects';
import Admin from './pages/Admin';
import Assistant from './pages/Assistant';
import Discovery from './pages/Discovery';
import { Accounts, ActivityLog, SearchRuns, SalesReports, ExportCenter, ServicePlaybook, DataQuality, Operations, TeamDirectory } from './pages/Workspace';

function AdminRoute({ children }: { children: React.ReactNode }) {
  const { user } = useAuth();
  return user?.role === 'Admin' ? children : <Navigate to="/dashboard" replace />;
}

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      refetchOnWindowFocus: false,
      retry: 1,
    },
  },
});

const App: React.FC = () => {
  return (
    <QueryClientProvider client={queryClient}>
      <Router>
        <AuthProvider>
          <Routes>
            {/* Public routes */}
            <Route path="/login" element={<Login />} />
            <Route path="/register" element={<Register />} />
            <Route path="/forgot-password" element={<ForgotPassword />} />
            <Route path="/reset-password" element={<ResetPassword />} />

            {/* Protected Layout Shell */}
            <Route path="/" element={<PrivateLayout />}>
              <Route index element={<Navigate to="/dashboard" replace />} />
              <Route path="dashboard" element={<Dashboard />} />
              <Route path="search" element={<Search />} />
              <Route path="crm" element={<Crm />} />
              <Route path="prospects" element={<Prospects />} />
              <Route path="discovery" element={<Discovery key="discovery" />} />
              <Route path="directory" element={<Discovery key="directory" library />} />
              <Route path="follow-ups" element={<Accounts key="followups" />} />
              <Route path="clients" element={<Accounts key="clients" clients />} />
              <Route path="activity" element={<ActivityLog />} />
              <Route path="search-runs" element={<SearchRuns />} />
              <Route path="reports" element={<SalesReports />} />
              <Route path="exports" element={<ExportCenter />} />
              <Route path="services" element={<ServicePlaybook />} />
              <Route path="team" element={<AdminRoute><TeamDirectory /></AdminRoute>} />
              <Route path="data-quality" element={<AdminRoute><DataQuality /></AdminRoute>} />
              <Route path="operations" element={<AdminRoute><Operations /></AdminRoute>} />
              <Route path="admin" element={<AdminRoute><Admin /></AdminRoute>} />
              <Route path="assistant" element={<Assistant />} />
            </Route>

            {/* Fallback */}
            <Route path="*" element={<Navigate to="/login" replace />} />
          </Routes>
        </AuthProvider>
      </Router>
    </QueryClientProvider>
  );
};

export default App;
