BEGIN;
CREATE TABLE IF NOT EXISTS ngs.cofre_confirmacoes (
    pop text NOT NULL,
    no text NOT NULL,
    nome text NOT NULL,
    revisao bigint NOT NULL CHECK(revisao>0),
    estado text NOT NULL CHECK(estado IN ('carregado','validado-reserva','revogado','erro')),
    instante timestamptz NOT NULL DEFAULT clock_timestamp(),
    PRIMARY KEY(pop,no,nome),
    FOREIGN KEY(pop,no,nome) REFERENCES ngs.cofre_pop(pop,no,nome) ON DELETE CASCADE
);
ALTER TABLE ngs.cofre_confirmacoes ENABLE ROW LEVEL SECURITY;
REVOKE ALL ON ngs.cofre_confirmacoes FROM PUBLIC;
GRANT SELECT ON ngs.cofre_confirmacoes TO ngs_app;
GRANT SELECT,INSERT,UPDATE ON ngs.cofre_confirmacoes TO ngs_coletor;
DROP POLICY IF EXISTS cofre_conf_admin ON ngs.cofre_confirmacoes;
CREATE POLICY cofre_conf_admin ON ngs.cofre_confirmacoes FOR SELECT TO ngs_app USING(current_user='ngs_app');
DROP POLICY IF EXISTS cofre_conf_sonda ON ngs.cofre_confirmacoes;
CREATE POLICY cofre_conf_sonda ON ngs.cofre_confirmacoes TO ngs_coletor USING(current_user='ngs_pop_'||pop)
    WITH CHECK(current_user='ngs_pop_'||pop
      AND instante BETWEEN clock_timestamp()-interval '30 seconds' AND clock_timestamp()+interval '2 seconds'
      AND EXISTS(SELECT 1 FROM ngs.cofre_pop c WHERE c.pop=cofre_confirmacoes.pop AND c.no=cofre_confirmacoes.no
          AND c.nome=cofre_confirmacoes.nome AND c.revisao=cofre_confirmacoes.revisao));
COMMIT;
