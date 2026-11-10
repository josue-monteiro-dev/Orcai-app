import { useState } from "react";
import { Link } from "react-router-dom";
import { Avatar, Button, Divider, ListItemIcon, Menu, MenuItem, Typography } from "@mui/material";
import {
  ExpandMoreOutlined,
  Logout,
  MenuBookOutlined,
  SettingsOutlined,
  TuneOutlined,
  WhatsApp,
} from "@mui/icons-material";
import { getSession, type Business } from "./api";
import { supportWhatsApp } from "./Billing";
import { openOnboardingGuide } from "./OnboardingGuide";

const initials = (name: string) =>
  name
    .split(/\s+/)
    .filter(Boolean)
    .slice(0, 2)
    .map((part) => part[0].toUpperCase())
    .join("") || "U";

/** Account menu at the top right: the only way to the business settings, the first-steps guide again, support and sign out. */
export default function ProfileMenu({ business, logout }: { business: Business | undefined; logout: () => void }) {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const name = getSession()?.name ?? "Você";
  const close = () => setAnchor(null);
  return (
    <>
      <Button
        color="inherit"
        className="profile-button"
        aria-label="Abrir menu do perfil"
        aria-haspopup="menu"
        aria-expanded={Boolean(anchor)}
        aria-controls={anchor ? "profile-menu" : undefined}
        onClick={(event) => setAnchor(event.currentTarget)}
        endIcon={<ExpandMoreOutlined className={anchor ? "profile-chevron open" : "profile-chevron"} />}
      >
        <Avatar src={business?.logoUrl ?? undefined} alt="" className="profile-avatar">
          {initials(name)}
        </Avatar>
        <span className="profile-name">{name}</span>
      </Button>
      <Menu
        id="profile-menu"
        anchorEl={anchor}
        open={Boolean(anchor)}
        onClose={close}
        anchorOrigin={{ vertical: "bottom", horizontal: "right" }}
        transformOrigin={{ vertical: "top", horizontal: "right" }}
        slotProps={{ paper: { sx: { minWidth: 240, mt: 1 } } }}
      >
        <div className="profile-menu-head">
          <Typography variant="subtitle2" noWrap>
            {name}
          </Typography>
          <Typography variant="caption" color="text.secondary" noWrap component="p">
            {business?.name ?? "Sua empresa"}
          </Typography>
        </div>
        <Divider />
        <MenuItem component={Link} to="/app/settings" onClick={close}>
          <ListItemIcon>
            <SettingsOutlined fontSize="small" />
          </ListItemIcon>
          Configurações
        </MenuItem>
        <MenuItem component={Link} to="/app/preferences" onClick={close}>
          <ListItemIcon>
            <TuneOutlined fontSize="small" />
          </ListItemIcon>
          Preferências
        </MenuItem>
        <MenuItem
          onClick={() => {
            close();
            openOnboardingGuide();
          }}
        >
          <ListItemIcon>
            <MenuBookOutlined fontSize="small" />
          </ListItemIcon>
          Rever primeiros passos
        </MenuItem>
        <MenuItem component="a" href={supportWhatsApp} target="_blank" rel="noopener noreferrer" onClick={close}>
          <ListItemIcon>
            <WhatsApp fontSize="small" />
          </ListItemIcon>
          Falar com o suporte
        </MenuItem>
        <Divider />
        <MenuItem
          onClick={() => {
            close();
            logout();
          }}
        >
          <ListItemIcon>
            <Logout fontSize="small" />
          </ListItemIcon>
          Sair
        </MenuItem>
      </Menu>
    </>
  );
}
