#!/bin/bash
set -euo pipefail
umask 077
[[ $EUID -eq 0 && $# -eq 2 && $1 =~ ^[a-f0-9]{64}$ && $2 =~ ^[a-z0-9_]{1,40}$ && $2 != local ]] || exit 2
hash=$1
pop=$2
for cmd in systemctl systemd-creds sha256sum tar runuser useradd userdel install; do command -v "$cmd" >/dev/null || { echo "Dependência ausente: $cmd"; exit 2; }; done
raiz=/opt/netgatewaysaver-sonda
dados=/var/lib/netgatewaysaver-sonda
unidade=/etc/systemd/system/netgatewaysaver-sonda.service
conta=ngs-sonda
if [[ -e $raiz || -e $dados || -e $unidade ]] || getent passwd "$conta" >/dev/null || getent group "$conta" >/dev/null; then
    echo 'Instalação/conta existente; não há substituição automática.'; exit 2
fi
estagio=$(mktemp -d /var/tmp/ngs-provisionamento.XXXXXXXX)
criou_raiz=0 criou_dados=0 criou_conta=0 criou_unidade=0 concluiu=0
limpar() {
    resultado=$?
    unset conexao || true
    if [[ $concluiu -ne 1 ]]; then
        if [[ $criou_unidade -eq 1 ]]; then
            systemctl disable --now netgatewaysaver-sonda.service >/dev/null 2>&1 || true
            rm -f -- "$unidade"
            systemctl daemon-reload || true
        fi
        if [[ $criou_raiz -eq 1 ]]; then rm -rf -- "$raiz"; fi
        if [[ $criou_dados -eq 1 ]]; then rm -rf -- "$dados"; fi
        if [[ $criou_conta -eq 1 ]]; then userdel "$conta" || true; fi
    fi
    rm -rf -- "$estagio"
    exit "$resultado"
}
trap limpar EXIT
IFS= read -r conexao
[[ -n $conexao && ${#conexao} -le 8192 ]] || exit 2
cat > "$estagio/publicacao.tar"
[[ $(sha256sum "$estagio/publicacao.tar" | cut -d' ' -f1) == "$hash" ]] || { echo 'Hash da transferência não confere.'; exit 2; }
tar --extract --file="$estagio/publicacao.tar" --directory="$estagio" --no-same-owner --no-same-permissions
[[ -f $estagio/publicacao/Netgatewaysaver.Sonda && -f $estagio/plano.json ]] || exit 2
[[ -z $(find "$estagio/publicacao" ! -type f ! -type d -print -quit) ]] || exit 2
nomes=$(<"$estagio/nomes.txt")
alvos=$(<"$estagio/alvos.txt")
[[ -z $nomes || $nomes =~ ^NGS_CRED_[A-Z0-9_]{1,80}(,NGS_CRED_[A-Z0-9_]{1,80})*$ ]] || exit 2
[[ ,$nomes, != *,NGS_CRED_BANCO,* && ( -z $alvos || $alvos =~ ^[A-Za-z0-9.,:_-]+$ ) ]] || exit 2
useradd --system --user-group --home-dir "$dados" --shell /usr/sbin/nologin "$conta"
criou_conta=1
mkdir -- "$raiz"; criou_raiz=1
mkdir -- "$dados"; criou_dados=1
chmod 0755 "$raiz"
chown "$conta:$conta" "$dados"
chmod 0700 "$dados"
install -d -m 0700 -o "$conta" -g "$conta" "$dados/$pop"
cp -R -- "$estagio/publicacao/." "$raiz/"
chown -R root:root "$raiz"
find "$raiz" -type d -exec chmod 0755 {} +
find "$raiz" -type f -exec chmod 0644 {} +
chmod 0755 "$raiz/Netgatewaysaver.Sonda"
install -m 0640 -o root -g "$conta" "$estagio/plano.json" "$raiz/plano.json"
printf '%s\n' "$conexao" | runuser -u "$conta" -- /bin/bash -c '
  set -euo pipefail
  IFS= read -r NGS_SONDA_BANCO
  export NGS_SONDA_BANCO
  exec /opt/netgatewaysaver-sonda/Netgatewaysaver.Sonda /opt/netgatewaysaver-sonda/plano.json --verificar-provisionamento
'
printf '%s' "$conexao" | systemd-creds encrypt --with-key=host --name=NGS_SONDA_BANCO - "$raiz/banco.cred"
unset conexao
chmod 0600 "$raiz/banco.cred"
if [[ -n $nomes ]]; then
    runuser -u "$conta" -- "$raiz/Netgatewaysaver.Sonda" --cofre-inicializar "$dados/$pop"
    echo 'Chave pública do nó (copiar por canal administrativo):'
    cat "$dados/$pop/cofre-publica.pem"
    echo
fi
cat > "$raiz/rodar.sh" <<'RUN'
#!/bin/bash
set -euo pipefail
export NGS_SONDA_BANCO="$(cat "$CREDENTIALS_DIRECTORY/NGS_SONDA_BANCO")"
export NGS_CRED_BANCO="$NGS_SONDA_BANCO"
exec /opt/netgatewaysaver-sonda/Netgatewaysaver.Sonda /opt/netgatewaysaver-sonda/plano.json
RUN
chmod 0755 "$raiz/rodar.sh"
cat > "$unidade" <<UNIT
[Unit]
Description=Netgatewaysaver - Sonda do POP
Wants=network-online.target
After=network-online.target
[Service]
Type=simple
User=$conta
Group=$conta
WorkingDirectory=$raiz
ExecStart=$raiz/rodar.sh
Environment=NGS_SONDA_DADOS=$dados
Environment=NGS_PLANOS_REMOTOS=1
Environment=NGS_PLANO_ALVOS=$alvos
Environment=NGS_COFRE_NOMES=$nomes
LoadCredentialEncrypted=NGS_SONDA_BANCO:$raiz/banco.cred
Restart=on-failure
RestartSec=15
UMask=0077
NoNewPrivileges=true
PrivateTmp=true
ProtectSystem=strict
ProtectHome=true
ProtectKernelTunables=true
ProtectKernelModules=true
ProtectControlGroups=true
ReadWritePaths=$dados
[Install]
WantedBy=multi-user.target
UNIT
criou_unidade=1
chmod 0644 "$unidade"
systemctl daemon-reload
systemctl enable --now netgatewaysaver-sonda.service
sleep 3
systemctl is-active --quiet netgatewaysaver-sonda.service
concluiu=1
echo 'Serviço ativo. Confira heartbeat e publique as credenciais cifradas dos sensores.'
