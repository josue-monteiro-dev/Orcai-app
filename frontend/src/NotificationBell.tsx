import { Link } from "react-router-dom";
import { Badge, IconButton } from "@mui/material";
import { NotificationsOutlined } from "@mui/icons-material";
import { useQuery } from "@tanstack/react-query";
import { api } from "./api";

export default function NotificationBell() {
  const count = useQuery({
    queryKey: ["notifications", "count"],
    queryFn: () => api<{ unread: number }>("/notifications/unread-count"),
    refetchInterval: 60_000,
  });
  const unread = count.data?.unread ?? 0;
  return (
    <IconButton
      component={Link}
      to="/app/notifications"
      aria-label={unread ? `Notificações: ${unread} não lidas` : "Notificações"}
    >
      <Badge badgeContent={unread} color="primary" max={99}>
        <NotificationsOutlined />
      </Badge>
    </IconButton>
  );
}
