package br.com.bloodpedia.remoto;

import android.app.Activity;
import android.app.AlertDialog;
import android.app.PendingIntent;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.PackageInstaller;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.VibrationEffect;
import android.os.Vibrator;
import android.provider.Settings;
import android.view.Gravity;
import android.view.View;
import android.view.WindowInsets;
import android.view.WindowInsetsController;
import android.view.WindowManager;
import android.webkit.JavascriptInterface;
import android.webkit.WebChromeClient;
import android.webkit.WebResourceError;
import android.webkit.WebResourceRequest;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.TextView;
import android.widget.Toast;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.ByteArrayOutputStream;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.util.regex.Pattern;

/**
 * Bloodpedia Remoto: abre a tela de controle servida pelo programa do PC (porta 8787) em tela cheia,
 * deitada e com a tela sempre ligada. Guarda o endereço do PC e verifica atualizações nas Releases do GitHub.
 */
public class Principal extends Activity {
    static final int PORTA = 8787;
    static final Pattern ENDERECO = Pattern.compile("^[A-Za-z0-9.\\-]{1,253}$");

    WebView web;
    SharedPreferences prefs;
    final Handler ui = new Handler(Looper.getMainLooper());
    static final long INTERVALO_VERIFICACAO = 6 * 60 * 60 * 1000L; // procura de novo se o app ficar aberto por horas
    long ultimaVerificacao = 0;
    FrameLayout raiz;
    LinearLayout faixa; // "Nova versão · Atualizar", por cima do jogo

    @Override
    protected void onCreate(Bundle b) {
        super.onCreate(b);
        prefs = getSharedPreferences("remoto", MODE_PRIVATE);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        if (Build.VERSION.SDK_INT >= 28)
            getWindow().getAttributes().layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES;

        web = new WebView(this);
        web.setBackgroundColor(Color.BLACK);
        WebSettings s = web.getSettings();
        s.setJavaScriptEnabled(true);
        s.setDomStorageEnabled(true);
        s.setMediaPlaybackRequiresUserGesture(false);
        s.setAllowFileAccess(false);
        s.setSupportZoom(false);
        s.setBuiltInZoomControls(false);
        web.setOverScrollMode(View.OVER_SCROLL_NEVER);
        web.addJavascriptInterface(new Ponte(), "App");
        web.setWebChromeClient(new WebChromeClient()); // alert/confirm/prompt do chat e dos ajustes
        web.setWebViewClient(new WebViewClient() {
            @Override
            public boolean shouldOverrideUrlLoading(WebView v, WebResourceRequest r) {
                // só navega no programa do PC e na tela de início do app; o resto abre fora
                Uri u = r.getUrl();
                String end = prefs.getString("endereco", "");
                boolean pc = "http".equals(u.getScheme()) && end.equalsIgnoreCase(u.getHost()) && u.getPort() == PORTA;
                boolean inicio = "file".equals(u.getScheme()) && u.getPath() != null && u.getPath().startsWith("/android_asset/");
                if (pc || inicio) return false;
                try { startActivity(new Intent(Intent.ACTION_VIEW, u)); } catch (Exception ignored) { }
                return true;
            }

            @Override
            public void onReceivedError(WebView v, WebResourceRequest r, WebResourceError e) {
                if (r.isForMainFrame()) inicio("Não deu para falar com o PC (" + e.getDescription() + "). O programa está aberto e o Tailscale ligado?");
            }
        });
        raiz = new FrameLayout(this);
        raiz.addView(web, new FrameLayout.LayoutParams(-1, -1));
        setContentView(raiz);
        telaCheia();

        String end = prefs.getString("endereco", "");
        if (end.isEmpty()) inicio(null); else abrirPc(end);
    }

    @Override
    protected void onResume() {
        super.onResume();
        telaCheia();
        web.onResume();
        long agora = System.currentTimeMillis();
        if (agora - ultimaVerificacao > INTERVALO_VERIFICACAO) { ultimaVerificacao = agora; verificarAtualizacao(false); }
    }

    @Override
    protected void onPause() { web.onPause(); super.onPause(); }

    @Override
    public void onWindowFocusChanged(boolean foco) { super.onWindowFocusChanged(foco); if (foco) telaCheia(); }

    @Override
    @SuppressWarnings("deprecation")
    public void onBackPressed() {
        new AlertDialog.Builder(this).setMessage("Sair do Bloodpedia Remoto?")
                .setPositiveButton("Sair", (d, w) -> finish()).setNegativeButton("Continuar", null).show();
    }

    @SuppressWarnings("deprecation")
    void telaCheia() {
        if (Build.VERSION.SDK_INT >= 30) {
            getWindow().setDecorFitsSystemWindows(false);
            WindowInsetsController c = getWindow().getInsetsController();
            if (c != null) {
                c.hide(WindowInsets.Type.systemBars());
                c.setSystemBarsBehavior(WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE);
            }
        } else {
            getWindow().getDecorView().setSystemUiVisibility(View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY | View.SYSTEM_UI_FLAG_FULLSCREEN
                    | View.SYSTEM_UI_FLAG_HIDE_NAVIGATION | View.SYSTEM_UI_FLAG_LAYOUT_STABLE
                    | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN);
        }
    }

    void inicio(String erro) {
        String url = "file:///android_asset/inicio.html";
        if (erro != null) url += "?erro=" + Uri.encode(erro);
        web.loadUrl(url);
    }

    void abrirPc(String end) { web.loadUrl("http://" + end + ":" + PORTA + "/?app=1"); }

    /** O que as páginas podem pedir ao app (window.App). */
    class Ponte {
        @JavascriptInterface public String versao() { return BuildConfig.VERSION_NAME; }
        @JavascriptInterface public String endereco() { return prefs.getString("endereco", ""); }

        @JavascriptInterface
        public void conectar(String end) {
            end = end == null ? "" : end.trim();
            if (end.startsWith("http://")) end = end.substring(7);
            int barra = end.indexOf('/'); if (barra >= 0) end = end.substring(0, barra);
            int dois = end.indexOf(':'); if (dois >= 0) end = end.substring(0, dois);
            if (!ENDERECO.matcher(end).matches()) { ui.post(() -> Toast.makeText(Principal.this, "Endereço inválido", Toast.LENGTH_SHORT).show()); return; }
            final String e = end;
            prefs.edit().putString("endereco", e).apply();
            ui.post(() -> abrirPc(e));
        }

        @JavascriptInterface public void trocarPc() { ui.post(() -> inicio(null)); }
        @JavascriptInterface public void atualizar() { ui.post(() -> verificarAtualizacao(true)); }

        @JavascriptInterface
        public void vibrar(String json) {
            try {
                Vibrator v = (Vibrator) getSystemService(Context.VIBRATOR_SERVICE);
                if (v == null || !v.hasVibrator()) return;
                Object o = new JSONArray("[" + json + "]").get(0);
                if (o instanceof JSONArray) {
                    JSONArray a = (JSONArray) o; long[] p = new long[a.length() + 1];
                    for (int i = 0; i < a.length(); i++) p[i + 1] = Math.min(1000, a.getLong(i));
                    v.vibrate(VibrationEffect.createWaveform(p, -1));
                } else v.vibrate(VibrationEffect.createOneShot(Math.max(1, Math.min(1000, ((Number) o).longValue())), VibrationEffect.DEFAULT_AMPLITUDE));
            } catch (Exception ignored) { }
        }
    }

    // ---------------- atualização pelo GitHub ----------------

    /** Compara "1.2.3" com "1.10.0" número a número. */
    static int comparar(String a, String b) {
        String[] x = a.replaceAll("[^0-9.]", "").split("\\."), y = b.replaceAll("[^0-9.]", "").split("\\.");
        for (int i = 0; i < Math.max(x.length, y.length); i++) {
            int p = i < x.length && !x[i].isEmpty() ? Integer.parseInt(x[i]) : 0, q = i < y.length && !y[i].isEmpty() ? Integer.parseInt(y[i]) : 0;
            if (p != q) return Integer.compare(p, q);
        }
        return 0;
    }

    static byte[] baixar(String url, int limite) throws Exception {
        for (int tentativas = 0; tentativas < 5; tentativas++) {
            HttpURLConnection c = (HttpURLConnection) new URL(url).openConnection();
            c.setConnectTimeout(15000); c.setReadTimeout(30000);
            c.setRequestProperty("Accept", "application/vnd.github+json, application/octet-stream");
            c.setInstanceFollowRedirects(false);
            int st = c.getResponseCode();
            if (st >= 300 && st < 400) { url = c.getHeaderField("Location"); c.disconnect(); continue; }
            if (st != 200) throw new Exception("HTTP " + st);
            try (InputStream in = c.getInputStream(); ByteArrayOutputStream out = new ByteArrayOutputStream()) {
                byte[] buf = new byte[65536]; int n, total = 0;
                while ((n = in.read(buf)) > 0) { total += n; if (total > limite) throw new Exception("arquivo grande demais"); out.write(buf, 0, n); }
                return out.toByteArray();
            }
        }
        throw new Exception("redirecionamentos demais");
    }

    void verificarAtualizacao(boolean pedido) {
        if (pedido) Toast.makeText(this, "Procurando atualização…", Toast.LENGTH_SHORT).show();
        new Thread(() -> {
            try {
                JSONObject r = new JSONObject(new String(baixar("https://api.github.com/repos/" + BuildConfig.REPO + "/releases/latest", 1 << 20), "UTF-8"));
                String tag = r.getString("tag_name").replaceFirst("^v", "");
                String apk = null; JSONArray as = r.getJSONArray("assets");
                for (int i = 0; i < as.length(); i++) {
                    JSONObject a = as.getJSONObject(i);
                    if (a.getString("name").endsWith(".apk")) { apk = a.getString("browser_download_url"); break; }
                }
                final String url = apk;
                boolean nova = url != null && comparar(tag, BuildConfig.VERSION_NAME) > 0;
                ui.post(() -> {
                    if (isFinishing()) return;
                    if (nova && pedido) instalar(url);
                    else if (nova) mostrarFaixa(tag, url);
                    else if (pedido) Toast.makeText(this, "Você já está na versão mais nova (" + BuildConfig.VERSION_NAME + ")", Toast.LENGTH_LONG).show();
                });
            } catch (Exception e) {
                if (pedido) ui.post(() -> Toast.makeText(this, "Não deu para procurar atualização: " + e.getMessage(), Toast.LENGTH_LONG).show());
            }
        }).start();
    }

    int dp(float v) { return Math.round(v * getResources().getDisplayMetrics().density); }

    /** Faixa discreta no alto da tela: não interrompe o jogo; some no ✕ e volta na próxima verificação. */
    void mostrarFaixa(String tag, String url) {
        esconderFaixa();
        faixa = new LinearLayout(this);
        faixa.setOrientation(LinearLayout.HORIZONTAL);
        faixa.setGravity(Gravity.CENTER_VERTICAL);
        faixa.setPadding(dp(14), dp(6), dp(6), dp(6));
        GradientDrawable fundo = new GradientDrawable();
        fundo.setColor(0xEB11130F); fundo.setCornerRadius(dp(22)); fundo.setStroke(dp(1), 0x66C6F04A);
        faixa.setBackground(fundo);
        faixa.setElevation(dp(6));

        TextView txt = new TextView(this);
        txt.setText("Nova versão " + tag);
        txt.setTextColor(0xFFE8ECDF); txt.setTextSize(13);
        faixa.addView(txt);

        TextView bt = new TextView(this);
        bt.setText("Atualizar");
        bt.setTextColor(0xFF182200); bt.setTextSize(13); bt.setTypeface(Typeface.DEFAULT_BOLD);
        bt.setPadding(dp(14), dp(6), dp(14), dp(6));
        GradientDrawable fbt = new GradientDrawable(); fbt.setColor(0xFFC6F04A); fbt.setCornerRadius(dp(16));
        bt.setBackground(fbt);
        LinearLayout.LayoutParams lbt = new LinearLayout.LayoutParams(-2, -2); lbt.leftMargin = dp(12);
        bt.setOnClickListener(v -> { esconderFaixa(); instalar(url); });
        faixa.addView(bt, lbt);

        TextView fechar = new TextView(this);
        fechar.setText("✕");
        fechar.setTextColor(0xFF9AA08F); fechar.setTextSize(15);
        fechar.setPadding(dp(10), dp(4), dp(6), dp(4));
        fechar.setOnClickListener(v -> esconderFaixa());
        faixa.addView(fechar);

        FrameLayout.LayoutParams lp = new FrameLayout.LayoutParams(-2, -2, Gravity.TOP | Gravity.CENTER_HORIZONTAL);
        lp.topMargin = dp(10);
        raiz.addView(faixa, lp);
    }

    void esconderFaixa() { if (faixa != null) { raiz.removeView(faixa); faixa = null; } }

    void instalar(String url) {
        if (!getPackageManager().canRequestPackageInstalls()) {
            Toast.makeText(this, "Permita instalar apps do Bloodpedia Remoto e toque em Atualizar de novo", Toast.LENGTH_LONG).show();
            startActivity(new Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, Uri.parse("package:" + getPackageName())));
            return;
        }
        Toast.makeText(this, "Baixando a atualização…", Toast.LENGTH_SHORT).show();
        new Thread(() -> {
            try {
                byte[] dados = baixar(url, 100 << 20);
                PackageInstaller pi = getPackageManager().getPackageInstaller();
                PackageInstaller.SessionParams sp = new PackageInstaller.SessionParams(PackageInstaller.SessionParams.MODE_FULL_INSTALL);
                sp.setAppPackageName(getPackageName());
                int id = pi.createSession(sp);
                try (PackageInstaller.Session ses = pi.openSession(id)) {
                    try (OutputStream o = ses.openWrite("app.apk", 0, dados.length)) { o.write(dados); ses.fsync(o); }
                    Intent i = new Intent(this, ResultadoInstalacao.class);
                    int flags = PendingIntent.FLAG_UPDATE_CURRENT | (Build.VERSION.SDK_INT >= 31 ? PendingIntent.FLAG_MUTABLE : 0);
                    ses.commit(PendingIntent.getBroadcast(this, id, i, flags).getIntentSender());
                }
            } catch (Exception e) {
                ui.post(() -> Toast.makeText(this, "Falha ao baixar a atualização: " + e.getMessage(), Toast.LENGTH_LONG).show());
            }
        }).start();
    }
}
