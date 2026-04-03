using UnityEngine;

public class Player : MonoBehaviour
{
    private bool isMoveForward = false;
    private bool isMoveLeft = false;
    private bool isMoving = false;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        if(Input.GetKey("W"))
        {
            isMoveForward = true;
            isMoving = true;
        }
        else if(Input.GetKey("S"))
        {
            isMoveForward = false;
            isMoving = true;
        }

        if (Input.GetKey("A"))
        {
            isMoveLeft = true;
            isMoving = true;


        }
        else if (Input.GetKey("D"))
        {
            isMoveLeft = false;
            isMoving = true;
        }
    
    }

    void FixedUpdate()
    {
        if(!isMoving)
        return;
        
        if(isMoveForward)
        {
            this.transform.Translate((isMoveForward == true ? -1:1)* this.transform.forward * Time.deltaTime);
        }
        isMoving = false;
        // if(isMoveLeft)
        // {
        //     this.transform.Translate((isMoveForward == true ? -1:1)* this.transform.left * Time.deltaTime);
        // }
    }
}
