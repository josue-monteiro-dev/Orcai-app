import { useState } from "react";
import { useNavigate } from "react-router-dom";
import {
  Alert,
  Button,
  Pagination,
  Paper,
  Stack,
  Switch,
  FormControlLabel,
} from "@mui/material";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "./api";
import { dateTimeLabel } from "./format";

type AppNotification = {
  id: string;
  title: string;
  message: string;
  link: string | null;
  isRead: boolean;
  createdAt: string;
};
type Page = {
  items: AppNotification[];
  totalPages: number;
  totalItems: number;
  unread: number;
};

export default function Notifications() {
  const navigate = useNavigate();
  const cache = useQueryClient();
  const [page, setPage] = useState(1);
  const [unreadOnly, setUnreadOnly] = useState(false);
  const query = useQuery({
    queryKey: ["notifications", "list", page, unreadOnly],
    queryFn: () =>
      api<Page>(
        `/notifications?page=${page}&pageSize=20&unreadOnly=${unreadOnly}`,
      ),
  });
  const invalidate = () =>
    void cache.invalidateQueries({ queryKey: ["notifications"] });
  const setRead = useMutation({
    mutationFn: ({ id, isRead }: { id: string; isRead: boolean }) =>
      api<void>("/notifications/" + id, {
        method: "PUT",
        body: JSON.stringify({ isRead }),
      }),
    onSuccess: invalidate,
  });
  const readAll = useMutation({
    mutationFn: () => api<void>("/notifications/read-all", { method: "POST" }),
    onSuccess: invalidate,
  });
  const open = (x: AppNotification) => {
    if (!x.isRead) setRead.mutate({ id: x.id, isRead: true });
    if (x.link?.startsWith("/app/")) navigate(x.link);
  };
  const error = query.error ?? setRead.error ?? readAll.error;
  return (
    <Stack spacing={3}>
      <div className="page-title">
        <div>
          <h1>Notificações</h1>
          <p>O que aconteceu com seus orçamentos, cobranças e compromissos.</p>
        </div>
        <Button
          onClick={() => readAll.mutate()}
          disabled={readAll.isPending || !query.data?.unread}
        >
          Marcar todas como lidas
        </Button>
      </div>
      <FormControlLabel
        control={
          <Switch
            checked={unreadOnly}
            onChange={(e) => {
              setUnreadOnly(e.target.checked);
              setPage(1);
            }}
          />
        }
        label="Somente não lidas"
      />
      {error && <Alert severity="error">{error.message}</Alert>}
      {query.isPending && <p role="status">Carregando…</p>}
      {query.data?.items.length === 0 && (
        <Paper className="empty-state">
          {unreadOnly
            ? "Nenhuma notificação não lida."
            : "Tudo tranquilo por aqui. Avisaremos quando um cliente abrir ou responder um orçamento."}
        </Paper>
      )}
      {query.data?.items.map((x) => (
        <Paper
          key={x.id}
          variant="outlined"
          className={"record-row notification" + (x.isRead ? "" : " is-unread")}
        >
          <button type="button" className="notification-body" onClick={() => open(x)}>
            <h3>{x.title}</h3>
            <p>{x.message}</p>
            <small>{dateTimeLabel(x.createdAt)}</small>
          </button>
          <Button
            size="small"
            disabled={setRead.isPending}
            onClick={() => setRead.mutate({ id: x.id, isRead: !x.isRead })}
          >
            {x.isRead ? "Marcar como não lida" : "Marcar como lida"}
          </Button>
        </Paper>
      ))}
      {(query.data?.totalPages ?? 0) > 1 && (
        <Pagination
          count={query.data!.totalPages}
          page={page}
          onChange={(_, value) => setPage(value)}
        />
      )}
    </Stack>
  );
}
