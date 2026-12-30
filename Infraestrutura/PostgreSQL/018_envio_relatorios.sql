BEGIN;
ALTER TABLE ngs.agendas_relatorios ADD COLUMN IF NOT EXISTS enviar_email boolean NOT NULL DEFAULT false;
ALTER TABLE ngs.execucoes_relatorios ADD COLUMN IF NOT EXISTS envio_estado text NOT NULL DEFAULT 'nao-solicitado'
    CHECK(envio_estado IN ('nao-solicitado','pendente','entregue','erro','cancelado'));
ALTER TABLE ngs.execucoes_relatorios ADD COLUMN IF NOT EXISTS envio_tentativas integer NOT NULL DEFAULT 0 CHECK(envio_tentativas BETWEEN 0 AND 3);
ALTER TABLE ngs.execucoes_relatorios ADD COLUMN IF NOT EXISTS envio_proxima timestamptz NOT NULL DEFAULT clock_timestamp();
ALTER TABLE ngs.execucoes_relatorios ADD COLUMN IF NOT EXISTS envio_erro text CHECK(envio_erro IS NULL OR length(envio_erro)<=128);
ALTER TABLE ngs.execucoes_relatorios ADD COLUMN IF NOT EXISTS envio_concluido timestamptz;
CREATE INDEX IF NOT EXISTS execucoes_relatorios_envio ON ngs.execucoes_relatorios(envio_proxima) WHERE envio_estado='pendente';
COMMIT;
