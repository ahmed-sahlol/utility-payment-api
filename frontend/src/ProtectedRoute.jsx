import { Navigate, Outlet, useLocation } from 'react-router-dom';
import { useAuth } from './AuthContext.jsx';
import Layout from './components/Layout.jsx';

export default function ProtectedRoute() {
  const { token } = useAuth();
  const location = useLocation();

  if (!token) return <Navigate to="/login" replace state={{ from: location }} />;

  return (
    <Layout>
      <Outlet />
    </Layout>
  );
}
