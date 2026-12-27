using UnityEngine;
using UnityEngine.UI;

// 参数页和直接打开车站场景时的答题页使用相同的输入和校验。
public static class DrillControls
{
    public static InputField TimeField(Transform root,Vector2 position)
    {
        var box=UIUtility.CreateBoxImage(root,"LimitSeconds",new Vector2(190,59),position,new Color32(31,62,76,255));
        box.raycastTarget=true;
        var text=UIUtility.CreateText(box.transform,"Seconds",GameSettings.Limit.ToString(),27,
            new Color32(110,240,212,255),TextAnchor.MiddleCenter,new Vector2(168,55),Vector2.zero);
        var field=box.gameObject.AddComponent<InputField>();
        field.textComponent=text;
        field.targetGraphic=box;
        field.contentType=InputField.ContentType.IntegerNumber;
        field.characterLimit=4;
        field.SetTextWithoutNotify(GameSettings.Limit.ToString());
        field.onEndEdit.AddListener(v=>Commit(field));
        return field;
    }

    public static void Commit(InputField field)
    {
        if(int.TryParse(field.text,out int value))GameSettings.Limit=value;
        field.SetTextWithoutNotify(GameSettings.Limit.ToString());
    }
}
