import { useState } from "react";
import { NavLink } from "react-router-dom";
import { Button, Drawer, Stack, Typography } from "@mui/material";
import { MenuOutlined, Logout } from "@mui/icons-material";
import { getSession } from "./api";
import { openOnboardingGuide } from "./OnboardingGuide";
export default function MobileNavigation({ logout }: { logout: () => void }) {
  const [open, setOpen] = useState(false);
  return (
    <>
      <nav className="mobile-nav" aria-label="Navegação principal">
        <Button component={NavLink} to="/app" end>
          Início
        </Button>
        <Button component={NavLink} to="/app/quotes">
          Orçamentos
        </Button>
        <Button component={NavLink} to="/app/charges">
          Cobranças
        </Button>
        <Button
          onClick={() => setOpen(true)}
          startIcon={<MenuOutlined />}
          aria-label="Abrir menu"
        >
          Menu
        </Button>
      </nav>
      <Drawer anchor="bottom" open={open} onClose={() => setOpen(false)}>
        <Stack spacing={1} sx={{ p: 3, pb: 5 }}>
          <Typography variant="h6">Seu espaço de trabalho</Typography>
          {[
            ["/app/crm", "CRM"],
            ["/app/conversations", "Conversas"],
            ["/app/agenda", "Agenda"],
            ["/app/notifications", "Notificações"],
            ["/app/customers", "Clientes"],
            ["/app/products", "Produtos/Serviços"],
            ["/app/plan", "Plano e IA"],
            ["/app/preferences", "Preferências"],
            ...(getSession()?.isAdmin ? [["/app/admin", "Administração"]] : []),
          ].map(([path, label]) => (
            <Button
              key={path}
              component={NavLink}
              to={path}
              onClick={() => setOpen(false)}
            >
              {label}
            </Button>
          ))}
          <Button
            onClick={() => {
              setOpen(false);
              openOnboardingGuide();
            }}
          >
            Primeiros passos
          </Button>
          <Button
            onClick={() => {
              setOpen(false);
              logout();
            }}
            startIcon={<Logout />}
          >
            Sair
          </Button>
        </Stack>
      </Drawer>
    </>
  );
}
