import React from 'react';
import { BrowserRouter as Router, Routes, Route, Navigate } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { AuthProvider, useAuth } from './context/AuthContext';
import PrivateLayout from './components/common/PrivateLayout';
import Login from './pages/Login';
import CompanySelect from './pages/CompanySelect';
import Dashboard from './pages/Dashboard';
import SalesDesk from './pages/SalesDesk';
import Settings from './pages/Settings';
import { ReviewQueue, KnowledgeBase, AiWorkbench, SalesInsights } from './pages/ReviewHub';
import Search from './pages/Search';
import Crm from './pages/Crm';
import Admin from './pages/Admin';
import Assistant from './pages/Assistant';
import Discovery from './pages/Discovery';
import TrainingGuide from './pages/TrainingGuide';
import ScheduledLeads from './pages/ScheduledLeads';
import { Accounts } from './pages/Workspace';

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
            <Route path="/select-company" element={<CompanySelect />} />

            {/* Protected Layout Shell */}
            <Route path="/" element={<PrivateLayout />}>
              <Route index element={<Navigate to="/sales" replace />} />
              <Route path="dashboard" element={<Dashboard />} />
              <Route path="sales" element={<SalesDesk />} />
              <Route path="settings" element={<Settings />} />
              <Route path="training" element={<TrainingGuide />} />
              <Route path="reviews" element={<ReviewQueue />} />
              <Route path="knowledge" element={<KnowledgeBase />} />
              <Route path="workbench" element={<AiWorkbench />} />
              <Route path="insights" element={<SalesInsights />} />
              <Route path="scheduled-leads" element={<ScheduledLeads />} />
              <Route path="discovery" element={<Discovery key="discovery" />} />
              <Route path="directory" element={<Discovery key="directory" library />} />
              <Route path="search" element={<Search />} />
              <Route path="prospects" element={<Navigate to="/crm" replace />} />
              <Route path="crm" element={<Crm />} />
              <Route path="follow-ups" element={<Accounts key="followups" />} />
              <Route path="assistant" element={<Assistant />} />
              <Route path="admin" element={<AdminRoute><Admin /></AdminRoute>} />

              {/* Legacy route redirects to keep flow minimal */}
              <Route path="clients" element={<Navigate to="/crm" replace />} />
              <Route path="search-runs" element={<Navigate to="/discovery" replace />} />
              <Route path="activity" element={<Navigate to="/sales" replace />} />
              <Route path="reports" element={<Navigate to="/sales" replace />} />
              <Route path="exports" element={<Navigate to="/crm" replace />} />
              <Route path="services" element={<Navigate to="/crm" replace />} />
              <Route path="team" element={<Navigate to="/admin" replace />} />
              <Route path="data-quality" element={<Navigate to="/admin" replace />} />
              <Route path="operations" element={<Navigate to="/admin" replace />} />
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
