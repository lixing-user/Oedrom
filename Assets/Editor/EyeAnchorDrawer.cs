#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// [EyeAnchor("storySprite")] 的 Inspector 繪製：
/// 數值欄位下方顯示立繪預覽與紅色十字準心，在圖片上點擊（或拖曳）就能設定眼睛位置。
/// 請放在 Editor 資料夾內。若專案使用 asmdef，Editor 組件需要參照執行階段組件。
/// </summary>
[CustomPropertyDrawer(typeof(EyeAnchorAttribute))]
public class EyeAnchorDrawer : PropertyDrawer
{
    private const float PreviewHeight = 240f;
    private const float Padding = 4f;

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        => EditorGUIUtility.singleLineHeight + Padding + PreviewHeight + Padding;

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        if (property.propertyType != SerializedPropertyType.Vector2)
        {
            EditorGUI.LabelField(position, label.text, "[EyeAnchor] 只能用在 Vector2 欄位");
            return;
        }

        // 第一行：數值欄位（不能呼叫 PropertyField，否則會再次進到這個繪製器造成無限遞迴）
        var line = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
        EditorGUI.BeginChangeCheck();
        Vector2 typed = EditorGUI.Vector2Field(line, label, property.vector2Value);
        if (EditorGUI.EndChangeCheck())
            property.vector2Value = new Vector2(Mathf.Clamp01(typed.x), Mathf.Clamp01(typed.y));

        // 預覽區
        var box = new Rect(position.x, line.yMax + Padding, position.width, PreviewHeight);
        EditorGUI.DrawRect(box, new Color(0.16f, 0.16f, 0.16f));

        var attr = (EyeAnchorAttribute)attribute;
        SerializedProperty spriteProp = property.serializedObject.FindProperty(attr.spriteField);
        var sprite = spriteProp != null ? spriteProp.objectReferenceValue as Sprite : null;

        if (sprite == null || sprite.texture == null)
        {
            EditorGUI.LabelField(box, "請先指定劇情立繪（" + attr.spriteField + "）", EditorStyles.centeredGreyMiniLabel);
            return;
        }

        // 依 sprite 的比例，縮放到預覽區內
        Rect sr = sprite.rect;
        float aspect = sr.width / sr.height;
        float h = box.height - 8f;
        float w = h * aspect;
        if (w > box.width - 8f)
        {
            w = box.width - 8f;
            h = w / aspect;
        }
        var img = new Rect(box.center.x - w / 2f, box.center.y - h / 2f, w, h);

        Texture2D tex = sprite.texture;
        var uv = new Rect(sr.x / tex.width, sr.y / tex.height, sr.width / tex.width, sr.height / tex.height);
        GUI.DrawTextureWithTexCoords(img, tex, uv);

        // 點擊或拖曳：設定眼睛位置
        Event e = Event.current;
        if (e.button == 0 &&
            (e.type == EventType.MouseDown || e.type == EventType.MouseDrag) &&
            img.Contains(e.mousePosition))
        {
            float nx = Mathf.Clamp01((e.mousePosition.x - img.x) / img.width);
            // GUI 座標的 y 向下，eyeAnchor 的 y 向上（原點在左下），所以要反過來
            float ny = Mathf.Clamp01(1f - (e.mousePosition.y - img.y) / img.height);
            property.vector2Value = new Vector2(Mathf.Round(nx * 1000f) / 1000f, Mathf.Round(ny * 1000f) / 1000f);
            e.Use();
            GUI.changed = true;
        }

        // 十字準心
        Vector2 eye = property.vector2Value;
        float ex = img.x + eye.x * img.width;
        float ey = img.yMax - eye.y * img.height;
        var red = new Color(1f, 0.25f, 0.25f, 1f);
        EditorGUI.DrawRect(new Rect(ex - 0.5f, img.y, 1f, img.height), red);
        EditorGUI.DrawRect(new Rect(img.x, ey - 0.5f, img.width, 1f), red);
        EditorGUI.DrawRect(new Rect(ex - 3f, ey - 3f, 6f, 6f), Color.yellow);
    }
}
#endif
