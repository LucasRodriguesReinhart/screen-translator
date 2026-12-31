package com.lnstudios.telatradutor.prova;

import android.app.Activity;
import android.content.Intent;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.LinearGradient;
import android.graphics.Paint;
import android.graphics.RectF;
import android.graphics.Shader;
import android.graphics.Typeface;
import android.os.Bundle;
import android.os.SystemClock;
import android.text.Layout;
import android.text.StaticLayout;
import android.text.TextPaint;
import android.util.Log;
import android.view.View;
import android.view.ViewTreeObserver;
import android.view.WindowInsets;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;

/**
 * Uma pagina para traduzir por cima: um artigo que rola ou um quadrinho. Em Java porque roda sozinha, sem o Kotlin do aplicativo.
 * O que acontece nela sai no registro do Android com a hora, para a prova medir.
 */
public final class PaginaActivity extends Activity {
    private static final String[][] ARTICLES = {
        {
            "The lighthouse keeper",
            "Every evening, when the last ships had gone home, the keeper climbed the stairs with a lamp in his hand and looked out at the sea.",
            "He had lived there for thirty years. The village thought he was a lonely man, but he had never felt alone, because the light always answered him.",
            "One night the wind broke the window, and the lamp went out. For the first time, the whole coast was dark.",
            "He waited until morning. Then he wrote a letter to his daughter, who lived on the other side of the ocean, and asked her to come back.",
            "She arrived in the spring, with two suitcases and a new lamp. Nobody in the village ever forgot that night.",
            "Years later, she told the story to her own children, sitting on the same stairs, while the light turned slowly over the water.",
        },
        {
            "A short history of tea",
            "Tea is the most popular drink in the world after water. People have grown it in the mountains of China for thousands of years.",
            "Merchants carried the leaves across the desert, and later across the sea. In the beginning, only rich families could buy it.",
            "Today almost every country has its own way of preparing it: with milk, with lemon, with mint, or with nothing at all.",
            "The best leaves are still picked by hand, early in the morning, before the sun becomes too strong.",
        },
    };

    private int article;
    private boolean comic;

    @Override protected void onCreate(Bundle state) { super.onCreate(state); take(getIntent()); }
    @Override protected void onNewIntent(Intent intent) { super.onNewIntent(intent); take(intent); }

    private void take(Intent intent) {
        article = intent.getIntExtra("artigo", 0);
        comic = intent.getBooleanExtra("quadrinho", false);
        boolean dark = intent.getBooleanExtra("escuro", false);
        getWindow().getDecorView().setSystemUiVisibility(dark ? 0 : View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR | View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR);
        int paper = dark ? 0xFF1B1B1F : 0xFFFBF8F1;
        getWindow().setStatusBarColor(paper);
        getWindow().setNavigationBarColor(paper);
        final View view = comic ? new Comic() : page(ARTICLES[article], paper, dark ? 0xFFE8E6E1 : 0xFF24211C);
        view.setBackgroundColor(paper);
        setContentView(view);
        view.setOnApplyWindowInsetsListener(new View.OnApplyWindowInsetsListener() {
            @SuppressWarnings("deprecation") @Override public WindowInsets onApplyWindowInsets(View v, WindowInsets insets) {
                v.setPadding(0, insets.getSystemWindowInsetTop(), 0, insets.getSystemWindowInsetBottom());
                return insets;
            }
        });
        view.getViewTreeObserver().addOnPreDrawListener(new ViewTreeObserver.OnPreDrawListener() {
            @Override public boolean onPreDraw() {
                view.getViewTreeObserver().removeOnPreDrawListener(this);
                Log.i("pagina", "pronta " + SystemClock.uptimeMillis());
                return true;
            }
        });
    }

    private int dp(float value) { return Math.round(value * getResources().getDisplayMetrics().density); }

    private View page(String[] texts, int paper, int ink) {
        LinearLayout list = new LinearLayout(this);
        list.setOrientation(LinearLayout.VERTICAL);
        list.setPadding(dp(24), dp(28), dp(24), dp(400));
        for (int i = 0; i < texts.length; i++) {
            TextView text = new TextView(this);
            text.setText(texts[i]);
            text.setTextColor(ink);
            text.setTextSize(i == 0 ? 27 : 17.5f);
            text.setTypeface(Typeface.create(i == 0 ? "sans-serif" : "serif", i == 0 ? Typeface.BOLD : Typeface.NORMAL));
            text.setLineSpacing(0, 1.25f);
            text.setPadding(0, 0, 0, dp(i == 0 ? 22 : 18));
            list.addView(text);
        }
        ScrollView scroll = new ScrollView(this);
        scroll.addView(list);
        scroll.setOnScrollChangeListener(new View.OnScrollChangeListener() {
            @Override public void onScrollChange(View v, int x, int y, int oldX, int oldY) { Log.i("pagina", "rolada " + y + " em " + SystemClock.uptimeMillis()); }
        });
        return scroll;
    }

    /** Baloes de fala sobre um desenho. */
    private final class Comic extends View {
        private final Paint paint = new Paint(Paint.ANTI_ALIAS_FLAG);
        Comic() { super(PaginaActivity.this); }

        @Override protected void onDraw(Canvas canvas) {
            float w = getWidth(), h = getHeight();
            paint.setShader(new LinearGradient(0, 0, w, h, 0xFF2D5D8C, 0xFFE59A54, Shader.TileMode.CLAMP));
            canvas.drawRect(0, 0, w, h, paint);
            paint.setShader(null);
            balloon(canvas, .06f, .10f, .62f, "Where have you been? I looked for you all night!", Color.WHITE, 0xFF111111, true);
            balloon(canvas, .34f, .42f, .60f, "I was trying to find the old map before the storm.", 0xFFFFF4C9, 0xFF3A2C12, true);
            balloon(canvas, .08f, .72f, .56f, "Then we have to leave tonight.", 0xFF23262E, Color.WHITE, false);
        }

        private void balloon(Canvas canvas, float x, float y, float wide, String text, int back, int ink, boolean round) {
            TextPaint pen = new TextPaint(Paint.ANTI_ALIAS_FLAG);
            pen.setTextSize(dp(19));
            pen.setColor(ink);
            pen.setTypeface(Typeface.create("sans-serif", Typeface.BOLD));
            int width = Math.round(getWidth() * wide), pad = dp(22);
            StaticLayout lines = StaticLayout.Builder.obtain(text, 0, text.length(), pen, width - 2 * pad).setAlignment(Layout.Alignment.ALIGN_CENTER).build();
            RectF box = new RectF(getWidth() * x, getHeight() * y, getWidth() * x + width, getHeight() * y + lines.getHeight() + 2 * pad);
            paint.setColor(back);
            float corner = round ? box.height() / 2.4f : dp(4);
            canvas.drawRoundRect(box, corner, corner, paint);
            canvas.save();
            canvas.translate(box.left + pad, box.top + pad);
            lines.draw(canvas);
            canvas.restore();
        }
    }
}
