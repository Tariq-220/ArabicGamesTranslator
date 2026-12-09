// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import android.app.Activity;
import android.view.View;
import android.widget.*;
import org.json.*;

/** Edits the live capture without putting the Xbox WebView in a background Activity. */
final class LiveCardEditor extends LinearLayout {
    private final Activity activity;
    private final JSONArray cards;
    private final FrameLayout picture;
    private final ScrollView settings;
    private final Button expand;
    private CardPreview editor;
    private boolean enlarged;
    private final Button outputTool;

    LiveCardEditor(Activity activity, Runnable close) {
        super(activity);
        this.activity = activity;
        cards = ReadingCards.load(activity);
        setOrientation(VERTICAL);
        setLayoutDirection(View.LAYOUT_DIRECTION_RTL);
        setBackgroundColor(Ui.BG);


        LinearLayout toolbar = new LinearLayout(activity);
        addView(toolbar);
        Button back = Ui.button(activity, toolbar, "العودة للبث", false, close);
        back.setLayoutParams(new LinearLayout.LayoutParams(0, Ui.dp(activity,48), 1));
        expand = Ui.button(activity, toolbar, "تكبير المعاينة", false, () -> {
            enlarged = !enlarged;
            layoutEditor();
        });
        expand.setLayoutParams(new LinearLayout.LayoutParams(0, Ui.dp(activity,48), 1));
        picture = new FrameLayout(activity);
        addView(picture, new LinearLayout.LayoutParams(-1, 0));
        LinearLayout tools = new LinearLayout(activity);
        addView(tools);
        addTool(tools, "مربع القراءة", false);
        outputTool=addTool(tools, "مربع الظهور", true);
        settings = new ScrollView(activity);
        LinearLayout settingsContent = Ui.column(activity);
        settings.addView(settingsContent);
        addView(settings,new LinearLayout.LayoutParams(-1,0,1));
        Spinner picker = new Spinner(activity);
        String[] labels=new String[cards.length()];
        for(int i=0;i<labels.length;i++)labels[i]=cards.optJSONObject(i).optString("name");
        picker.setAdapter(new ArrayAdapter<>(activity,android.R.layout.simple_spinner_dropdown_item,labels));
        settingsContent.addView(picker);
        LinearLayout fields = Ui.column(activity);
        settingsContent.addView(fields);
        picker.setOnItemSelectedListener(new AdapterView.OnItemSelectedListener() {
            @Override public void onNothingSelected(AdapterView<?> parent) {}
            @Override public void onItemSelected(AdapterView<?> parent,View view,int position,long id) {
                select(position,fields);
            }
        });
        if(cards.length()>0)select(0,fields);
        addOnLayoutChangeListener((v,l,t,r,b,ol,ot,or,ob)->{if(r-l!=or-ol||b-t!=ob-ot)layoutEditor();});
    }

    private void select(int index,LinearLayout fields) {
        JSONObject card=cards.optJSONObject(index);
        if(card==null)return;
        editor=new CardPreview(activity,card,ReadingCards.COLORS[index%ReadingCards.COLORS.length],()->ReadingCards.save(activity,cards));
        outputTool.setVisibility(LabelPlacement.applies(card.optString("kind"))?GONE:VISIBLE);
        picture.removeAllViews();
        picture.addView(editor,new FrameLayout.LayoutParams(-1,-1));
        fields.removeAllViews();
        if("dialogue".equals(card.optString("kind"))){
            fields.addView(Ui.text(activity,"اسحب المربع لتغيير موضعه، واسحب زاويته لتغيير حجمه.",14));
            android.content.SharedPreferences preferences=activity.getSharedPreferences("reading",0);
            Switch recovery=new Switch(activity);
            recovery.setText("استعادة الحوار إذا خرج عن مربع القراءة");
            recovery.setTextColor(Ui.TEXT);
            recovery.setChecked(preferences.getBoolean("dialogueRecovery",true));
            recovery.setOnCheckedChangeListener((button,on)->{
                preferences.edit().putBoolean("dialogueRecovery",on).apply();
                CaptureService.readingChanged();
            });
            fields.addView(recovery);
        }else{
            Switch enabled=new Switch(activity);
            enabled.setText("تفعيل البطاقة");
            enabled.setTextColor(Ui.TEXT);
            enabled.setChecked(card.optBoolean("enabled"));
            enabled.setOnCheckedChangeListener((button,on)->save(card,"enabled",on));
            fields.addView(enabled);
        }
        if(LabelPlacement.applies(card.optString("kind")))
            LabelPlacement.picker(activity,fields,card,()->ReadingCards.save(activity,cards));
        if("map".equals(card.optString("kind")))MapCardPolicy.picker(activity,fields,card,()->ReadingCards.save(activity,cards));
        if("notification".equals(card.optString("kind")))
            ReadingCardsActivity.number(fields,"حجم خط التنبيه",card.optInt("fontSize",28),14,96,2,value->save(card,"fontSize",value));
    }

    private void save(JSONObject card,String key,Object value){
        try{card.put(key,value);ReadingCards.save(activity,cards);}catch(JSONException ignored){}
    }

    private Button addTool(LinearLayout tools,String label,boolean output){
        Button button=Ui.button(activity,tools,label,false,()->{
            if(editor!=null){editor.output=output;editor.invalidate();}
        });
        button.setLayoutParams(new LinearLayout.LayoutParams(0,Ui.dp(activity,48),1));
        return button;
    }

    private void layoutEditor(){
        int compact=Math.min(getWidth()*9/16,getHeight()*53/100);
        settings.setVisibility(enlarged?GONE:VISIBLE);
        expand.setText(enlarged?"تصغير المعاينة":"تكبير المعاينة");
        LinearLayout.LayoutParams current=(LinearLayout.LayoutParams)picture.getLayoutParams();
        int height=enlarged?0:compact;
        float weight=enlarged?1:0;
        if(current.height!=height||current.weight!=weight)picture.setLayoutParams(new LinearLayout.LayoutParams(-1,height,weight));
    }
}
