using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI; // Используйте using TMPro; если у вас TMP_Dropdown

public class DropdownController : MonoBehaviour
{
    [Header("Ссылки на компоненты")]
    public PhysicsWorld gameSettings; // Ссылка на первый скрипт
    public TMP_Dropdown myDropdown;       // Ссылка на компонент Dropdown

    void Start()
    {
        PopulateDropdown();
    }

    // Метод для автоматического заполнения Dropdown
    void PopulateDropdown()
    {
        // 1. Очищаем старые варианты, если они были
        myDropdown.ClearOptions();

        // 2. Получаем все имена из enum в виде массива строк
        string[] enumNames = Enum.GetNames(typeof(PhysicsWorld.IntegrationMethod));

        // 3. Превращаем массив в список строк
        List<string> options = new List<string>(enumNames);

        // 4. Добавляем их в Dropdown
        myDropdown.AddOptions(options);

        // 5. Устанавливаем текущее выбранное значение в соответствии с enum
        myDropdown.value = (int)gameSettings.method;

        // 6. Подписываемся на событие изменения значения
        myDropdown.onValueChanged.AddListener(OnDropdownValueChanged);
    }

    // Метод, который вызывается при смене элемента в Dropdown
    void OnDropdownValueChanged(int index)
    {
        // Приводим int индекс обратно к нашему enum и сохраняем в первый скрипт
        gameSettings.method = (PhysicsWorld.IntegrationMethod)index;

        Debug.Log($"Сложность изменена на: {gameSettings.method}");
    }

    void OnDestroy()
    {
        // Хорошая практика — отписываться от событий при уничтожении объекта
        if (myDropdown != null)
        {
            myDropdown.onValueChanged.RemoveListener(OnDropdownValueChanged);
        }
    }
}
