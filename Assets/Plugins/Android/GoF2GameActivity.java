// GoF2GameActivity.java
// Remake: the game's Android activity, Unity's UnityPlayerGameActivity with one change to its game view. GameActivity's
// text input (games-activity 4.4.0, GameTextInput's InputConnection.onKey) handles a key event the on-screen keyboard
// sends to the view by editing its text and then calling InputMethodManager.restartInput, and a restart ends the
// keyboard's key repeat: Gboard sends Backspace to the game's view as key events (KEYCODE_DEL; the view isn't a text
// editor), so holding it deleted one character and stopped (players' reports; seen in logcat on a Galaxy S24 Ultra:
// sendKeyEvent DEL -> deleteSurroundingTextInCodePoints -> closeConnection -> startInput reason APP_CALLED_RESTART_INPUT_API).
// The view here takes the soft keyboard's Backspace while the game's keyboard is up and makes the same edit through the
// input connection (as GameTextInput's processKeyEvent does: finish the composition, delete the selection or the code
// point before the cursor), tells the keyboard where the cursor now is, and leaves the restart out. Everything else (other
// keys, a hardware keyboard's Backspace, the keyboard closed) goes on as before. Put in the manifest in place of
// UnityPlayerGameActivity by the Editor's AndroidGameActivity. In Unity's package to reach its view class.
// Remake (#369, Android 12 / MIUI 13 after the 2026-11-20 update): the status bar stayed on screen over the pause button
// and the Mod Builder's tabs although the player settings ask for full screen. The system bars are hidden again whenever
// the window gets the focus back, on resume, and two seconds after the system shows them (a swipe, the keyboard closing):
// immersive, a swipe from the edge shows them for a moment.

package com.unity3d.player;

import android.content.Context;
import android.os.Build;
import android.os.Bundle;
import android.view.View;
import android.view.WindowInsets;
import android.view.WindowInsetsController;
import android.text.Editable;
import android.text.Selection;
import android.view.KeyEvent;
import android.view.inputmethod.BaseInputConnection;
import android.view.inputmethod.EditorInfo;
import android.view.inputmethod.InputMethodManager;

import com.google.androidgamesdk.GameActivity;

public class GoF2GameActivity extends UnityPlayerGameActivity
{
    class KeyRepeatSurfaceView extends GameActivitySurfaceView
    {
        KeyRepeatSurfaceView(GameActivity activity) { super(activity); }

        @Override public boolean dispatchKeyEvent(KeyEvent event)
        {
            if (event.getKeyCode() == KeyEvent.KEYCODE_DEL && (event.getFlags() & KeyEvent.FLAG_SOFT_KEYBOARD) != 0)
            {
                // The view's own connection, only while the game's keyboard is up (null otherwise); the EditorInfo is a
                // throwaway the call copies the connection's into.
                com.google.androidgamesdk.gametextinput.InputConnection ic = onCreateInputConnection(new EditorInfo());
                if (ic != null && ic.getSoftKeyboardActive())
                {
                    if (event.getAction() == KeyEvent.ACTION_DOWN) deleteBack(ic);
                    return true;
                }
            }
            return super.dispatchKeyEvent(event);
        }

        void deleteBack(com.google.androidgamesdk.gametextinput.InputConnection ic)
        {
            Editable text = ic.getEditable();
            if (text == null) return;
            ic.beginBatchEdit();
            ic.finishComposingText();
            int start = Selection.getSelectionStart(text), end = Selection.getSelectionEnd(text);
            if (start >= 0 && end > start) ic.commitText("", 1);
            else ic.deleteSurroundingTextInCodePoints(1, 0);
            ic.endBatchEdit();   // GameTextInput passes the new text to the game here
            InputMethodManager imm = (InputMethodManager) getContext().getSystemService(Context.INPUT_METHOD_SERVICE);
            if (imm != null)
                imm.updateSelection(this, Selection.getSelectionStart(text), Selection.getSelectionEnd(text),
                                    BaseInputConnection.getComposingSpanStart(text), BaseInputConnection.getComposingSpanEnd(text));
        }
    }

    final Runnable hideBars = this::hideSystemBars;

    @SuppressWarnings("deprecation")
    void hideSystemBars()
    {
        View decor = getWindow().getDecorView();
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R)
        {
            WindowInsetsController c = decor.getWindowInsetsController();
            if (c == null) return;
            c.setSystemBarsBehavior(WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE);
            c.hide(WindowInsets.Type.systemBars());
        }
        else
            decor.setSystemUiVisibility(View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY | View.SYSTEM_UI_FLAG_FULLSCREEN
                | View.SYSTEM_UI_FLAG_HIDE_NAVIGATION | View.SYSTEM_UI_FLAG_LAYOUT_STABLE
                | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN);
    }

    @SuppressWarnings("deprecation")
    @Override protected void onCreate(Bundle savedInstanceState)
    {
        super.onCreate(savedInstanceState);
        View decor = getWindow().getDecorView();
        // the bars shown (no FULLSCREEN flag): hidden again a little later, as a sticky swipe would
        decor.setOnSystemUiVisibilityChangeListener(v ->
        {
            if ((v & View.SYSTEM_UI_FLAG_FULLSCREEN) == 0) { decor.removeCallbacks(hideBars); decor.postDelayed(hideBars, 2000); }
        });
        hideSystemBars();
    }

    @Override protected void onResume()
    {
        super.onResume();
        hideSystemBars();
    }

    @Override public void onWindowFocusChanged(boolean hasFocus)
    {
        super.onWindowFocusChanged(hasFocus);
        if (hasFocus) hideSystemBars();
    }

    @Override public void onSoftwareKeyboardVisibilityChanged(boolean visible)
    {
        super.onSoftwareKeyboardVisibilityChanged(visible);
        if (!visible) { View decor = getWindow().getDecorView(); decor.removeCallbacks(hideBars); decor.postDelayed(hideBars, 300); }
    }

    @Override protected InputEnabledSurfaceView createSurfaceView()
    {
        return new KeyRepeatSurfaceView(this);
    }
}
